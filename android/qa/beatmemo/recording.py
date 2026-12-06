"""Exercise the recording input and saved WAV on an Android test device."""
import re
import struct
import subprocess
import time
import xml.etree.ElementTree as ET


def adb(*args):
    return subprocess.check_output(["adb", *args], text=True, stderr=subprocess.STDOUT, timeout=40).strip()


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
        candidates = []
        for node in view.iter("node"):
            labels = (node.get("text"), node.get("content-desc"))
            seen.extend(value for value in labels if value)
            match = label.fullmatch if isinstance(label, re.Pattern) else (
                lambda value: value == label or value.startswith(label + " ·")
            )
            if any(value and match(value) for value in labels):
                x1, y1, x2, y2 = map(int, re.findall(r"\d+", node.attrib["bounds"]))
                if x1 < x2 and y1 < y2:
                    candidates.append(node)
        if candidates:
            return max(candidates, key=lambda node: node.get("clickable") == "true")
        time.sleep(1)
    raise AssertionError(f"Missing {label!r}. Visible labels: {seen}")


def tap(label, scroll_sheet=False):
    node = wait_for(label)
    x1, y1, x2, y2 = map(int, re.findall(r"\d+", node.attrib["bounds"]))
    if scroll_sheet:
        width, height = map(int, re.search(r"(\d+)x(\d+)", adb("shell", "wm", "size")).groups())
        for _ in range(3):
            if y2 - y1 >= 24 and y2 <= height - 24:
                break
            x = str(width // 4)
            adb("shell", "input", "swipe", x, str(height - 70), x, str(height - 260), "350")
            node = wait_for(label)
            x1, y1, x2, y2 = map(int, re.findall(r"\d+", node.attrib["bounds"]))
        assert y2 - y1 >= 24, f"{label!r} is clipped after scrolling: {(x1, y1, x2, y2)}"
    print(f"Tap {label!r} on {node.attrib['class']} at {(x1, y1, x2, y2)}", flush=True)
    adb("shell", "input", "tap", str((x1 + x2) // 2), str((y1 + y2) // 2))


def start(activity):
    for attempt in range(5):
        try:
            print(adb("shell", "am", "start", "-n", activity), flush=True)
            return
        except subprocess.CalledProcessError as failure:
            print(f"Activity start attempt {attempt + 1}: {failure.output}", flush=True)
            if attempt == 4:
                raise
            time.sleep(2)


package = "com.afrosoftware.beatmemo.sync"
activity = package + "/com.afrosoftware.beatmemo.MainActivity"
assert "Success" in adb("install", "-g", "prior.apk")
start(activity)
tap("Record a take")
wait_for("Built-in microphone")
time.sleep(1)
tap("Save take")
wait_for("Open studio")
assert "Success" in adb("install", "-r", "-g", "app/build/outputs/apk/localTest/app-localTest.apk")
start(activity)
wait_for("4 notebooks · 5 recordings")
tap("Record a take")
wait_for("Built-in microphone")
time.sleep(2)
tap("Save take")
wait_for("Open studio")
folder = "/sdcard/Music/BeatMemo"
files = adb("shell", "ls", folder).splitlines()
assert len(files) == 2 and all(path.endswith(".wav") for path in files), files
for name in files:
    pcm = subprocess.check_output(["adb", "exec-out", "cat", f"{folder}/{name}"], timeout=20)
    assert pcm[:4] == b"RIFF" and pcm[8:12] == b"WAVE"
    assert len(pcm) > 44 and struct.unpack_from("<I", pcm, 40)[0] == len(pcm) - 44
tap("Open studio")
tap("Add from library")
wait_for("Add from your library")
tap("Ember melody", scroll_sheet=True)
wait_for("2 clips")
tap("Add marker")
wait_for("Marker label")
adb("shell", "input", "text", "Studio%smarker")
if "mInputShown=true" in adb("shell", "dumpsys", "input_method"):
    adb("shell", "input", "keyevent", "KEYCODE_BACK")
tap("Save")
wait_for("Studio marker")
tap("Play mix")
wait_for(re.compile(r"(?!0:00\.00$)\d+:\d{2}\.\d{2}"))
wait_for("Play mix")
tap("Save mix as take")
wait_for("Open studio")
print("Verified in-place upgrade, earlier take retention, active input, WAV saves, and Studio timeline and mixdown.")

tap("Waveform settings")
tap("Beat grid BPM")
adb("shell", "input", "keyevent", "KEYCODE_MOVE_END")
for _ in range(5):
    adb("shell", "input", "keyevent", "KEYCODE_DEL")
adb("shell", "input", "text", "120")
if "mInputShown=true" in adb("shell", "dumpsys", "input_method"):
    adb("shell", "input", "keyevent", "KEYCODE_BACK")
tap("Save waveform settings", scroll_sheet=True)
wait_for("120 BPM")
width, height = map(int, re.search(r"(\d+)x(\d+)", adb("shell", "wm", "size")).groups())
x = str(width // 4)
adb("shell", "input", "swipe", x, str(height - 150), x, str(height - 345), "350")
tap("Set cue 1")
wait_for("Jump to cue 1 Cue 1")
tap("Loop forward")
wait_for("0:00.00 – 0:02.00")
print("Verified waveform BPM editing, hot cues, and a forward beat loop on the installed Android package.")