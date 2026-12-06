"""Exercise the recording input and saved WAV on an Android test device."""
import re
import struct
import subprocess
import time
import xml.etree.ElementTree as ET


def adb(*args):
    return subprocess.check_output(["adb", *args], text=True, timeout=40).strip()


def wait_for(label):
    end = time.monotonic() + 60
    seen = []
    while time.monotonic() < end:
        try:
            adb("shell", "uiautomator", "dump", "/sdcard/beatmemo-ui.xml")
            view = ET.fromstring(adb("shell", "cat", "/sdcard/beatmemo-ui.xml"))
        except (subprocess.SubprocessError, ET.ParseError):
            continue
        seen = []
        for node in view.iter("node"):
            labels = (node.get("text"), node.get("content-desc"))
            seen.extend(value for value in labels if value)
            if any(value and (value == label or value.startswith(label + " ·")) for value in labels):
                return node
        time.sleep(1)
    raise AssertionError(f"Missing {label!r}. Visible labels: {seen}")


def tap(label):
    node = wait_for(label)
    x1, y1, x2, y2 = map(int, re.findall(r"\d+", node.attrib["bounds"]))
    adb("shell", "input", "tap", str((x1 + x2) // 2), str((y1 + y2) // 2))


assert "Success" in adb("install", "-g", "app/build/outputs/apk/localTest/app-localTest.apk")
adb("shell", "am", "start", "-W", "-n", "com.afrosoftware.beatmemo.sync/com.afrosoftware.beatmemo.MainActivity")
tap("Record a take")
wait_for("Built-in microphone")
time.sleep(2)
tap("Save take")
folder = "/sdcard/Music/BeatMemo"
deadline = time.monotonic() + 30
files = []
while time.monotonic() < deadline:
    try:
        files = adb("shell", "ls", folder).splitlines()
        if files:
            break
    except subprocess.CalledProcessError:
        pass
    time.sleep(1)
assert len(files) == 1 and files[0].endswith(".wav"), files
pcm = subprocess.check_output(["adb", "exec-out", "cat", f"{folder}/{files[0]}"], timeout=20)
assert pcm[:4] == b"RIFF" and pcm[8:12] == b"WAVE"
assert len(pcm) > 44 and struct.unpack_from("<I", pcm, 40)[0] == len(pcm) - 44
print("Verified the actual microphone label and a complete WAV in Music/BeatMemo.")
