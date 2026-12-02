"""Check the repository index for documentation and QA evidence paths."""

import os
import subprocess
import sys


ALLOWED_DOCS = {
    "README.md",
    "AGENTS.md",
    "Assets/Menu/Coin/Coin_20/Source~/README.md",
    "Assets/Menu/Coin/Source~/README.md",
    "Assets/Playground/DisplayProps/Source~/HonedGranite/README.md",
    "Assets/Playground/DisplayProps/Source~/README.md",
}
DOC_SUFFIXES = (".md", ".markdown", ".mdx")
EVIDENCE_DIRECTORIES = {
    "artifacts",
    "evidence",
    "logs",
    "qa-evidence",
    "recordings",
    "reports",
    "screenshots",
    "test-results",
    "testresults",
}
EVIDENCE_SUFFIXES = (".log", ".junit", ".nunit", ".trx")
EVIDENCE_FILES = {
    "checks.txt",
    "frames.csv",
    "fractures.csv",
    "impacts.csv",
    "junit.xml",
    "nunit.xml",
    "test-results.xml",
    "testresults.xml",
}


def policy_violation(path):
    normalized = path.lower()
    directory, separator, _ = normalized.partition("/")
    filename = normalized.rsplit("/", 1)[-1].removesuffix(".meta")
    if (
        (separator and directory in EVIDENCE_DIRECTORIES)
        or filename.endswith(EVIDENCE_SUFFIXES)
        or filename in EVIDENCE_FILES
    ):
        return "Attach QA evidence to the Multica issue."
    if (
        (separator and directory == "docs")
        or normalized == "docs.meta"
        or (filename.endswith(DOC_SUFFIXES) and path not in ALLOWED_DOCS)
    ):
        return "Move long-form documentation to the Multica knowledge base."
    return None


def main():
    paths = subprocess.check_output(["git", "ls-files", "--cached", "-z"])
    violations = 0
    for raw_path in paths.split(b"\0"):
        if not raw_path:
            continue
        path = os.fsdecode(raw_path)
        message = policy_violation(path)
        if message:
            print(f"{path!r}: {message}", file=sys.stderr)
            violations += 1

    if violations:
        return 1
    print("Repository document policy passed.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
