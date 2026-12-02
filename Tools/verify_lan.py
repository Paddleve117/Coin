#!/usr/bin/env python3
"""Drive two real Linux Players through the Menu via X11."""
import argparse
import contextlib
from concurrent.futures import ThreadPoolExecutor
import os
import re
from pathlib import Path
import subprocess
import time

WIDTH, HEIGHT = 1490, 824


def wait_for(condition, label, timeout=18):
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        result = condition()
        if result:
            return result
        time.sleep(0.10)
    raise AssertionError(label)


@contextlib.contextmanager
def process(args, **options):
    with subprocess.Popen(args, **options) as child:
        try:
            yield child
        finally:
            if child.poll() is None:
                child.terminate()
                try:
                    child.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    child.kill()


class Player:
    def __init__(self, stack, executable, evidence, role, extra=()):
        read_fd, write_fd = os.pipe()
        try:
            stack.enter_context(process(
                ["Xvfb", "-displayfd", str(write_fd), "-screen", "0",
                 f"{WIDTH}x{HEIGHT}x24", "-nolisten", "tcp"],
                pass_fds=(write_fd,),
            ))
        finally:
            os.close(write_fd)
        with os.fdopen(read_fd) as server_number:
            display = server_number.readline().strip()
        if not display:
            raise RuntimeError("Xvfb failed to allocate a display")
        self.env = {**os.environ, "DISPLAY": f":{display}"}
        self.log = evidence / f"{role}.log"
        self.role = role
        self.evidence = evidence
        self.child = stack.enter_context(process(
            [str(executable), "-screen-fullscreen", "0", "-screen-width", str(WIDTH),
             "-screen-height", str(HEIGHT), "-force-glcore", "-job-worker-count", "3",
             "-coinLanTrace", "-logFile", str(self.log), *extra],
            env=self.env, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
        ))
        self.expect("UnloadTime:", timeout=40)
        self.window = wait_for(self.find_window, f"{self.role}: X11 window missing")
        self.run("xdotool", "windowfocus", "--sync", self.window)
        wait_for(self.ready, f"{self.role}: startup never rendered", timeout=25)
        self.capture("startup")

    def run(self, *args):
        return subprocess.run(args, env=self.env, check=True, capture_output=True)

    def text(self):
        if not self.log.exists():
            return ""
        return self.log.read_text(encoding="utf-8", errors="replace")

    def expect(self, pattern, count=1, timeout=18):
        def matches():
            if self.child.poll() is not None:
                raise RuntimeError(f"{self.role} exited {self.child.returncode}")
            return self.text().count(pattern) >= count

        wait_for(matches, f"{self.role}: missing #{count} of {pattern!r}", timeout)

    def find_window(self):
        result = subprocess.run(
            ["xdotool", "search", "--onlyvisible", "--pid", str(self.child.pid)],
            env=self.env, capture_output=True, text=True,
        )
        return result.stdout.splitlines()[-1] if result.stdout else None

    def ready(self):
        pixel = self.run("import", "-window", "root", "-crop", "1x1+12+12",
                         "-colorspace", "Gray", "-depth", "8", "gray:-").stdout
        return bool(pixel and pixel[0] > 96)

    def click(self, x, y, hold=0.24):
        self.run("xdotool", "mousemove", str(x), str(y), "mousedown", "1")
        time.sleep(hold)
        self.run("xdotool", "mouseup", "1")
        time.sleep(0.21)

    def type(self, value):
        for index, part in enumerate(value.split(":")):
            if index:
                self.run("xdotool", "keydown", "Shift_L")
                time.sleep(0.12)
                self.run("xdotool", "keydown", "semicolon")
                time.sleep(0.12)
                self.run("xdotool", "keyup", "semicolon", "keyup", "Shift_L")
                time.sleep(0.13)
            self.run("xdotool", "type", "--clearmodifiers", "--delay", "85", part)

    def direct(self, address):
        count = self.text().count("open Direct Dialog")
        self.click(1073, 718)
        self.expect("open Direct Dialog", count=count + 1)
        self.click(678, 394)
        self.type(address)
        self.click(891, 523)

    def record(self, stack, name, seconds=8):
        return stack.enter_context(process(
            ["ffmpeg", "-hide_banner", "-loglevel", "error", "-f", "x11grab",
             "-framerate", "10", "-video_size", f"{WIDTH}x{HEIGHT}", "-i",
             self.env["DISPLAY"], "-t", str(seconds), "-vf", "scale=744:412",
             "-c:v", "libx264", "-threads", "2", "-preset", "ultrafast", "-pix_fmt",
             "yuv420p", str(self.evidence / f"{self.role}-{name}.mp4")],
            env=self.env,
        ))

    def capture(self, name):
        self.run("import", "-window", "root", str(self.evidence / f"{self.role}-{name}.png"))

    def browser(self):
        count = self.text().count("browser ready")
        self.click(125, 574)
        self.expect("browser ready", count=count + 1)

    def host(self, locked=True, capacity=4):
        self.browser()
        self.click(1310, 716)
        self.expect("open Create Dialog")
        if capacity == 2:
            self.click(818, 384)
            self.click(818, 384)
        self.click(654, 329)
        self.type("dea-583 lan")
        if locked:
            self.click(575, 436)
            self.click(659, 489)
            self.type("coin583")
        self.capture("create")
        self.click(889, 583)
        self.expect("[LAN client] lobby revision=1 members=1")

    def password(self, value):
        self.click(678, 394)
        self.type(value)
        self.click(891, 523)


def first_milestone(host, guest):
    host.host()
    guest.browser()
    time.sleep(2)
    guest.capture("discovered")
    guest.click(735, 323)
    time.sleep(1.5)
    assert "[LAN client] admitted" not in guest.text(), "locked room admitted without a password"
    assert "[LAN client] lobby" not in guest.text(), "locked room received a lobby before admission"
    guest.capture("password")
    guest.password("coin583")
    guest.expect("[LAN client] admitted member=2 preAdmissionLobby=0")
    guest.expect("[LAN client] lobby revision=2 members=2")
    host.capture("lobby")
    guest.capture("lobby")
    host.click(204, 726)
    host.expect("[LAN server] host closed")
    guest.expect("[LAN client] returned reason=房主已关闭服务器")
    guest.capture("returned")


def run_parallel(*actions):
    with ThreadPoolExecutor(max_workers=len(actions)) as pool:
        for future in [pool.submit(action) for action in actions]:
            future.result()


def lobby_cases(host, guest, third, address):
    host.host(locked=True, capacity=2)
    guest.browser()
    guest.direct("256.0.0.1:0")
    guest.capture("invalid-address")
    assert "[LAN client] joining" not in guest.text()
    guest.click(550, 525)
    guest.direct("192.0.2.1:38384")
    guest.expect("returned reason=无法连接服务器")
    guest.capture("unreachable-address")

    guest.direct(address)
    guest.expect("password challenge retry=0")
    guest.click(550, 525)
    guest.expect("returned reason=已取消加入")
    guest.direct(address)
    guest.expect("password challenge retry=0", count=2)
    guest.password("wrong")
    guest.expect("password challenge retry=1")
    guest.capture("password-retry")
    guest.password("coin583")
    guest.expect("members=2 seats=0,0 colors=-1,-1")
    guest.click(626, 660)
    guest.type("spectator chat")
    guest.click(1270, 660)
    host.expect("chat from member=2")
    guest.expect("chat from member=2")
    guest.capture("spectator-chat")

    third.browser()
    third.direct(address)
    third.expect("password challenge retry=0")
    third.password("coin583")
    third.expect("returned reason=服务器已满")
    third.capture("full")

    run_parallel(lambda: host.click(711, 241), lambda: guest.click(711, 241))
    winner = wait_for(
        lambda: re.search(r"members=2 seats=([12]),0", host.text()),
        "Neither player won the seat",
    ).group(1)
    second = guest if winner == "1" else host
    first = host if winner == "1" else guest
    second.click(1150, 242)
    other = "2" if winner == "1" else "1"
    guest.expect(f"members=2 seats={winner},{other} colors=0,1")
    first.click(713, 239)
    assert "colors=0,1" in first.text().split("lobby revision=")[-1]
    first.click(503, 240)
    first.capture("color-picker")
    first.click(697, 412)
    guest.expect(f"members=2 seats={winner},{other} colors=2,1")
    second.click(1270, 309)
    guest.expect(f"members=2 seats={winner},0 colors=2,-1")
    guest.click(210, 729)
    host.expect("departed member=2 online=1")
    third.direct(address)
    third.expect("password challenge retry=0", count=2)
    third.password("coin583")
    third.expect("admitted member=3 preAdmissionLobby=0")
    third.capture("joined-after-release")
    host.click(210, 729)
    third.expect("returned reason=房主已关闭服务器")


def coin_cases(host, guest, address, impaired, stack, video, via_list=False):
    host.host(locked=False)
    guest.browser()
    if via_list:
        time.sleep(1.8)
        guest.capture("discovered")
        guest.click(735, 323)
        guest.expect("discovered=True")
    else:
        guest.direct(address)
    guest.expect("admitted member=2 preAdmissionLobby=0")
    assert "password challenge" not in guest.text()
    host.click(711, 241)
    guest.click(1150, 242)
    host.expect("members=2 seats=1,2 colors=0,1")
    guest.expect("members=2 seats=1,2 colors=0,1")
    videos = [player.record(stack, "coins") for player in (host, guest)] if video else []
    host.click(1042, 169)
    host.expect("[coins client] epoch=1")
    guest.expect("[coins client] epoch=1")
    def second_flick():
        host.expect("predicted input seat=0")
        time.sleep(0.18 if impaired else 0.06)
        guest.click(898, 583, hold=0.11)

    run_parallel(lambda: host.click(898, 583, hold=0.11), second_flick)
    host.expect("[coins client] predicted input seat=0")
    guest.expect("[coins client] predicted input seat=1")
    host.expect("[coins server] input seat=0")
    host.expect("[coins server] input seat=1")
    if impaired:
        guest.expect("Unity Transport simulator 55ms")
        host.expect("late rollback epoch=1")
    guest.capture("coins")
    host.expect("[coins server] final epoch=1 tick=360")
    for player in (host, guest):
        player.expect("[coins client] final epoch=1 tick=360")
    authority = re.search(r"server\] final epoch=1 tick=360 hash=(\S+)", host.text())[1]
    server_frames = re.findall(r"server\] confirm epoch=1 tick=(\d+) hash=(\S+) "
                               r"commands=(\d+,\d+) contact=(\d+)", host.text())
    assert [int(row[0]) for row in server_frames] == list(range(1, 361)), "Authority lost a confirmed frame"
    first_contact = next((tick for tick, _, _, contact in server_frames if contact == "1"), None)
    assert first_contact, "No PhysX collision occurred"
    for seat, player in enumerate((host, guest)):
        prediction = re.search(r"client\] final epoch=1 tick=360 corrected=(\S+) server=(\S+)", player.text())
        assert prediction[1] == prediction[2] == authority, f"{player.role} final state did not converge"
        peer_frames = re.findall(r"client\] confirm epoch=1 tick=(\d+) predicted=(\S+) server=(\S+) "
                                 r"commands=(\d+,\d+)/(\d+,\d+) contact=\d+/(\d+)", player.text())
        assert [(tick, server, commands, contact)
                for tick, _, server, _, commands, contact in peer_frames] == server_frames
        shot, shot_tick = re.search(rf"predicted input seat={seat} id=(\d+) tick=(\d+)", player.text()).groups()
        assert re.search(rf"client\] send epoch=1 member=\d+ id={shot} tick={shot_tick} queued=True", player.text())
        assert re.search(rf"server\] receive epoch=1 member=\d+ seat={seat} id={shot} tick={shot_tick} ", host.text())
        assert re.search(rf"server\] input seat={seat} id={shot} tick={shot_tick} live=\d+ confirmed=\d+", host.text())
        server_frame = server_frames[int(shot_tick) - 1]
        assert server_frame[2].split(",")[seat] == shot, f"{player.role} shot missing from authority frame {shot_tick}"
        assert server_frames[-1][2].split(",")[seat] == shot, f"{player.role} command missing at the final frame"
        player.expect("FIRST_DIVERGENCE")
        assert re.search(r"reconcile .* replay=[1-9]\d*", player.text()), f"{player.role} failed to replay"
        if impaired and player is guest:
            corrections = re.findall(r"reconcile epoch=1 tick=(\d+) replay=(\d+) pending=(\d*)", player.text())
            assert any(pending == shot and int(tick) < int(shot_tick) <= int(tick) + int(replay)
                       for tick, replay, pending in corrections), "Guest never replayed its pending shot"
            assert peer_frames[int(shot_tick) - 1][3].split(",")[seat] == shot, "Guest lost the replayed shot"
        print(f"{player.role}: seat={seat} command={shot} confirmed_tick={shot_tick} final={authority}")
        player.capture("coins-complete")
    print(f"Authority: 360 confirmed frames, first contact={first_contact}")
    for recording in videos:
        assert recording.wait(timeout=15) == 0, "UI recording failed"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("player", type=Path)
    parser.add_argument("evidence", type=Path)
    parser.add_argument("--scenario", choices=("first", "lobby", "coins", "impaired"), default="first")
    parser.add_argument("--address", help="Host LAN IPv4:port, needed for direct-connection scenarios")
    parser.add_argument("--via-list", action="store_true", help="Use LAN discovery to join the coin scenarios")
    parser.add_argument("--video", action="store_true", help="Record both coin views with ffmpeg")
    args = parser.parse_args()
    if args.via_list and args.scenario not in {"coins", "impaired"}:
        parser.error("--via-list applies to coin scenarios")
    if args.scenario != "first" and not args.address and not args.via_list:
        parser.error("--address is required for this scenario")
    evidence = args.evidence.resolve()
    evidence.mkdir(parents=True, exist_ok=False)
    with contextlib.ExitStack() as stack:
        trace = ("-coinTrialTrace",) if args.scenario in {"coins", "impaired"} else ()
        impairment = ("-coinTrialImpair",) if args.scenario == "impaired" else ()
        host = Player(stack, args.player.resolve(), evidence, "host", trace)
        guest = Player(stack, args.player.resolve(), evidence, "guest", trace + impairment)
        third = Player(stack, args.player.resolve(), evidence, "third") if args.scenario == "lobby" else None
        try:
            if args.scenario == "first":
                first_milestone(host, guest)
            elif args.scenario == "lobby":
                lobby_cases(host, guest, third, args.address)
            else:
                coin_cases(host, guest, args.address, bool(impairment), stack, args.video, args.via_list)
        except BaseException:
            for player in (host, guest, third):
                if player is not None:
                    player.capture("failure")
            raise
    print(f"LAN scenario {args.scenario} passed. Evidence: {evidence}")


if __name__ == "__main__":
    main()
