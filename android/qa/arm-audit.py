"""Check exact catalog APKs without an ARM-to-x86 translation layer."""
import base64
from concurrent.futures import ThreadPoolExecutor
import hashlib
import json
from pathlib import Path
import re
import subprocess
import sys
import time
from urllib.request import Request, urlopen

folder = Path(sys.argv[1])
key = Path("android/src/main/assets/release-public.pem")
baselines = json.loads(Path("android/qa/upgrade-baselines.json").read_text())
manifest = json.loads(Path("release/android-catalog.json").read_text())
payload = base64.b64decode(manifest["payload"], validate=True)
(folder / "catalog.payload").write_bytes(payload)
(folder / "catalog.signature").write_bytes(base64.b64decode(manifest["signature"], validate=True))
subprocess.run(["openssl", "dgst", "-sha256", "-verify", key, "-signature",
                folder / "catalog.signature", folder / "catalog.payload"], check=True)
catalog = json.loads(payload)
assert catalog["channel"] == "afrosoftware-android-v1"
apps = [app for app in catalog["apps"] if app["package"] == "com.dj24.app"]
assert len(apps) == 1 and apps[0]["code"] == 3


def fetch(release, path):
    request = Request(release["url"], headers={
        "User-Agent": "AfroSoftware-Android-QA/1.0 (+https://afrosoftware.com/software)",
    })
    for attempt in range(3):
        try:
            with urlopen(request, timeout=90) as stream, path.open("wb") as out:
                while block := stream.read(1024 * 1024):
                    out.write(block)
            break
        except OSError as error:
            if attempt == 2:
                raise OSError(f"Could not fetch {release['url']}: {error}") from error
            time.sleep(2 ** attempt)
    with path.open("rb") as apk:
        assert hashlib.file_digest(apk, "sha256").hexdigest() == release["sha256"], release["url"]
    if "bytes" in release:
        assert path.stat().st_size == release["bytes"]


def fetch_family(app):
    pkg = app["package"]
    fetch(app, folder / (pkg + ".apk"))
    if pkg in baselines:
        fetch(baselines[pkg], folder / (pkg + ".old.apk"))


def adb(*args, timeout=70):
    return subprocess.check_output(["adb", *args], stderr=subprocess.STDOUT, text=True, timeout=timeout).strip()


def install(pkg, code, apk):
    assert "Success" in adb("install", "-r", apk, timeout=150)
    assert re.search(rf"\bversionCode={code}\b", adb("shell", "dumpsys", "package", pkg))


assert adb("shell", "uname", "-m") == "aarch64"
abis = adb("shell", "getprop", "ro.product.cpu.abilist").split(",")
assert "arm64-v8a" in abis and "x86_64" not in abis, abis
with ThreadPoolExecutor(max_workers=4) as executor:
    list(executor.map(fetch_family, apps))

report = {"api": int(adb("shell", "getprop", "ro.build.version.sdk")),
          "abis": abis, "installed": [], "upgraded": [], "launched": [], "errors": {}}
for app in apps:
    pkg = app["package"]
    try:
        adb("logcat", "-b", "crash", "-c")
        if pkg in baselines:
            install(pkg, baselines[pkg]["code"], folder / (pkg + ".old.apk"))
        install(pkg, app["code"], folder / (pkg + ".apk"))
        report["installed"].append(pkg)
        if pkg in baselines:
            report["upgraded"].append(pkg)
        component = adb("shell", "cmd", "package", "resolve-activity", "--brief",
                        "-a", "android.intent.action.MAIN", "-c", "android.intent.category.LAUNCHER", pkg)
        target = component.splitlines()[-1]
        assert target.startswith(pkg + "/"), component
        result = adb("shell", "am", "start", "-W", "-n", target, timeout=50)
        assert "Status: ok" in result, result
        time.sleep(3)
        assert adb("shell", "pidof", pkg)
        assert f"Process: {pkg}," not in adb("logcat", "-b", "crash", "-d")
        report["launched"].append(pkg)
        adb("shell", "am", "force-stop", pkg)
        print("Passed", pkg, app["version"], flush=True)
    except (AssertionError, subprocess.SubprocessError) as error:
        crash = adb("logcat", "-b", "crash", "-d")[-3200:]
        report["errors"][pkg] = f"{error}\n{crash}".strip()
        print("Failed", pkg, report["errors"][pkg], flush=True)
    Path("native-arm-report.json").write_text(json.dumps(report, indent=2))
assert not report["errors"], list(report["errors"])
