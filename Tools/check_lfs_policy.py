#!/usr/bin/env python3
"""Check Git's staged tree or the commits about to be pushed."""

import argparse
from functools import cached_property
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys


LIMIT = 104857600
POINTER_LIMIT = 1024
POINTER_HEADER = re.compile(
    rb"version (?:https://(?:git-lfs|hawser)\.github\.com/spec/v1|http://git-media\.io/v/2)(?:\r?\n|$)"
)


def git(*args, input=None):
    return subprocess.run(["git", *args], input=input, stdout=subprocess.PIPE, check=True).stdout


def commit_id(ref):
    return git("rev-parse", "--verify", "--end-of-options", f"{ref}^{{commit}}").strip().decode()


def lfs_paths(tree, paths):
    if not paths:
        return set()
    records = git(
        "check-attr", f"--source={tree}", "--stdin", "-z", "filter",
        input=b"\0".join(sorted(paths)) + b"\0",
    ).split(b"\0")
    return {path for path, value in zip(records[0::3], records[2::3]) if value == b"lfs"}


def pointer(blob_id, size):
    if not 0 < size < POINTER_LIMIT:
        return None
    data = git("cat-file", "blob", blob_id)
    if not POINTER_HEADER.match(data.lstrip()):
        return None
    if subprocess.run(
        ["git", "lfs", "pointer", "--check", "--strict", "--stdin"], input=data
    ).returncode:
        raise ValueError("invalid or non-canonical Git LFS pointer")
    fields = dict(line.split(b" ", 1) for line in data.splitlines())
    return fields[b"oid"].removeprefix(b"sha256:").decode(), int(fields[b"size"])


class Check:
    def __init__(self):
        self.errors = 0
        self.verified_sizes = {}
        self.large_files = set()

    @cached_property
    def media_dir(self):
        for line in git("lfs", "env").splitlines():
            if line.startswith(b"LocalMediaDir="):
                return Path(os.fsdecode(line.removeprefix(b"LocalMediaDir=")))
        raise ValueError("Git LFS did not report its local object directory")

    def verify_object(self, oid, declared_size):
        if oid not in self.verified_sizes:
            digest = hashlib.sha256()
            size = 0
            try:
                with (self.media_dir / oid[:2] / oid[2:4] / oid).open("rb") as stream:
                    for chunk in iter(lambda: stream.read(1024 * 1024), b""):
                        size += len(chunk)
                        digest.update(chunk)
            except FileNotFoundError as exc:
                raise ValueError(f"LFS object {oid} is missing locally. Fetch it with Git LFS.") from exc
            if digest.hexdigest() != oid:
                raise ValueError(f"LFS object {oid} failed SHA-256 verification")
            self.verified_sizes[oid] = size
        size = self.verified_sizes[oid]
        if size != declared_size:
            raise ValueError(f"LFS object {oid} has {size} bytes; pointer declares {declared_size}")
        return size

    def check_blob(self, path, blob_id, size, uses_lfs):
        lfs_pointer = pointer(blob_id, size)
        if lfs_pointer:
            oid, declared_size = lfs_pointer
            size = self.verify_object(oid, declared_size)
            if size <= LIMIT:
                raise ValueError(f"{size} bytes must be stored as a regular Git blob")
            if not uses_lfs:
                raise ValueError(f"{size}-byte LFS object needs a path rule in .gitattributes")
            self.large_files.add((path, oid, size))
        elif size > LIMIT:
            raise ValueError(f"{size} bytes exceeds {LIMIT}; stage this path through Git LFS")
        elif uses_lfs:
            raise ValueError(f"{size}-byte Git blob must have its LFS path rule removed")

    def check_tree(self, tree, parents, label):
        parent_changes = {
            parent: set(git("diff", "--name-only", "--no-renames", "-z", parent, tree).split(b"\0")[:-1])
            for parent in parents
        }
        # A merge inherits changes already present in any parent.
        changed = set.intersection(*parent_changes.values()) if parents else set()
        attributes_changed = any(
            path.rsplit(b"/", 1)[-1] == b".gitattributes"
            for changes in parent_changes.values()
            for path in changes
        )
        if parents and not changed and not attributes_changed:
            return

        blobs = {}
        for record in git("ls-tree", "-r", "-l", "-z", "--full-tree", tree).split(b"\0")[:-1]:
            meta, path = record.split(b"\t", 1)
            mode, _, blob_id, size = meta.split()
            if mode in (b"100644", b"100755") and (not parents or attributes_changed or path in changed):
                blobs[path] = (blob_id.decode(), int(size))

        tracked = lfs_paths(tree, blobs)
        inherited = set()
        if attributes_changed:
            for parent, changes in parent_changes.items():
                same_blob = blobs.keys() - changes
                parent_tracked = lfs_paths(parent, same_blob)
                inherited.update(same_blob - (tracked ^ parent_tracked))

        for path in sorted(blobs.keys() - inherited):
            try:
                self.check_blob(path, *blobs[path], path in tracked)
            except ValueError as exc:
                print(f"{label} {display_path(path)}: {exc}", file=sys.stderr)
                self.errors += 1


def display_path(path):
    return json.dumps(os.fsdecode(path), ensure_ascii=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--staged", action="store_true", help="check the index (default)")
    mode.add_argument("--push", metavar="TIP", help="check each outgoing commit through TIP")
    parser.add_argument("--exclude", action="append", default=[], metavar="REMOTE_REF",
                        help="exclude commits reachable from a remote ref (repeatable)")
    args = parser.parse_args()
    if bool(args.exclude) != bool(args.push):
        parser.error("--push TIP requires at least one --exclude REMOTE_REF, and vice versa")

    os.chdir(os.fsdecode(git("rev-parse", "--show-toplevel").rstrip(b"\r\n")))
    check = Check()
    if args.push:
        tip = commit_id(args.push)
        excluded = [commit_id(ref) for ref in args.exclude]
        for line in git("rev-list", "--reverse", "--topo-order", "--parents", tip, "--not", *excluded).splitlines():
            commit, *parents = line.decode().split()
            check.check_tree(commit, parents, commit)
    else:
        tree = git("write-tree").strip().decode()
        check.check_tree(tree, [commit_id("HEAD")], "index")

    if check.errors:
        return 1
    for path, oid, size in sorted(check.large_files):
        print(f"LFS {size} bytes sha256:{oid} {display_path(path)}")
    print(f"LFS policy passed ({len(check.large_files)} new or updated LFS path/object pairs).")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (OSError, subprocess.CalledProcessError) as exc:
        sys.exit(f"LFS policy check could not complete: {exc}")
