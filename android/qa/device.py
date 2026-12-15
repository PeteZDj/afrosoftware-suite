"""Exercise the released APKs, including Android's installer handoff."""
import base64
from concurrent.futures import ThreadPoolExecutor
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import time
import urllib.request
import xml.etree.ElementTree as ET

root = Path(__file__).resolve().parents[2]
folder = Path(sys.argv[2])
apps = json.loads((root / "release/android-products.json").read_text(encoding="utf-8-sig"))
baselines = json.loads((root / "android/qa/upgrade-baselines.json").read_text(encoding="utf-8-sig"))
store = "com.afrosoftware.suite"
isp = "com.afrosoftware.ispvu"
voice = "com.afrosoftware.voicepage"

def download(url):
    request=urllib.request.Request(url,headers={"User-Agent":"AfroSoftware-Android-QA/1.0 (+https://afrosoftware.com/software)"})
    return urllib.request.urlopen(request,timeout=90)

def verify_catalog(manifest, name):
    payload = base64.b64decode(manifest["payload"], validate=True)
    payload_path = folder / (name + ".payload")
    signature_path = folder / (name + ".sig")
    payload_path.write_bytes(payload)
    signature_path.write_bytes(base64.b64decode(manifest["signature"], validate=True))
    subprocess.run(["openssl", "dgst", "-sha256", "-verify",
                    str(root / "android/src/main/assets/release-public.pem"),
                    "-signature", str(signature_path), str(payload_path)], check=True)
    channel = json.loads(payload)
    assert channel["channel"] == "afrosoftware-android-v1"
    return channel["apps"]

def verified_apk(app, release, target):
    for attempt in range(3):
        try:
            with download(release["url"]) as src, target.open("wb") as out:
                while data := src.read(1024 * 1024):
                    out.write(data)
            break
        except OSError:
            if attempt == 2:
                raise
            time.sleep(2 ** attempt)
    with target.open("rb") as data:
        assert hashlib.file_digest(data, "sha256").hexdigest() == release["sha256"], release["url"]
    if "bytes" in release:
        assert target.stat().st_size == release["bytes"], release["url"]
    tools = Path(os.environ["ANDROID_HOME"]) / "build-tools/36.0.0"
    cert = subprocess.check_output([tools / "apksigner", "verify", "--min-sdk-version", "29",
                                    "--print-certs", target], text=True)
    signers = re.findall(r"^Signer #\d+ certificate SHA-256 digest: ([a-f0-9]+)$", cert, re.M)
    assert signers == [app["certificate"]], str(target)
    badging = subprocess.check_output([tools / "aapt", "dump", "badging", target], text=True)
    assert f"name='{app['package']}' versionCode='{release['code']}'" in badging.splitlines()[0], str(target)
    if "version" in release:
        assert f"versionName='{release['version']}'" in badging.splitlines()[0], str(target)
        assert f"sdkVersion:'{release['minSdk']}'" in badging, str(target)
        native = next((line for line in badging.splitlines() if line.startswith("native-code:")), "")
        assert sorted(re.findall(r"'([^']+)'", native)) == sorted(release["abis"]), str(target)
    print("Verified APK", target.name, "versionCode", release["code"], flush=True)

def fetch():
    candidate = json.loads((root / "release/android-catalog.json").read_text(encoding="utf-8-sig"))
    assert verify_catalog(candidate, "candidate") == apps
    with download("https://afrosoftware.com/downloads/android/catalog.json") as source:
        live = verify_catalog(json.load(source), "public")
    # A staged version must follow the exact last published APK and preserve its signer.
    published = {app["package"]: app for app in live}
    assert set(published) == {app["package"] for app in apps}
    for app in apps:
        public = published[app["package"]]
        if public["code"] != app["code"]:
            older = baselines.get(app["package"])
            assert older and public["code"] < app["code"], app["package"]
            assert public["certificate"] == app["certificate"], app["package"]
            for key in ("url", "code", "sha256"):
                assert public[key] == older[key], (app["package"], key)
            continue
        for key in ("url", "code", "bytes", "sha256", "certificate"):
            assert public[key] == app[key], (app["package"], key)

    def verify(app):
        pkg = app["package"]
        icons = list((root / "android/src/main/res").glob("drawable*/icon_" + pkg.replace(".", "_") + ".*"))
        assert len(icons) == 1, f"Expected one launcher icon for {pkg}: {icons}"
        verified_apk(app, app, folder / (pkg + ".apk"))
        if pkg in baselines:
            older = baselines[pkg]
            assert older["code"] < app["code"]
            verified_apk(app, older, folder / (pkg + ".old.apk"))

    with ThreadPoolExecutor(max_workers=4) as pool:
        requested = set(sys.argv[3:])
        list(pool.map(verify, [app for app in apps if not requested or app["package"] in requested]))

def adb(*args,timeout=45):
    return subprocess.check_output(["adb",*args],text=True,errors="replace",timeout=timeout).strip()

def nodes():
    try:
        adb("shell","uiautomator","dump","/sdcard/afro-window.xml",timeout=10)
        return list(ET.fromstring(adb("shell","cat","/sdcard/afro-window.xml")).iter("node"))
    except (ET.ParseError,subprocess.SubprocessError):
        return []

def wait_for(find,seconds=45):
    end=time.monotonic()+seconds
    seen=[]
    while time.monotonic()<end:
        seen=nodes()
        for n in seen:
            if find(n):return n
        time.sleep(.5)
    raise AssertionError("Missing screen element. Visible: "+str([(x.get("text"),x.get("content-desc")) for x in seen if x.get("text") or x.get("content-desc")][:40]))

def has(n,s):
    return s.lower() in (n.get("text","")+" "+n.get("content-desc","")).lower()

def tap(n):
    x,y,x2,y2=map(int,re.findall(r"\d+",n.get("bounds","")))
    adb("shell","input","tap",str((x+x2)//2),str((y+y2)//2))

def click_text(s,seconds=45):
    tap(wait_for(lambda n:has(n,s),seconds))

def store_button(description):
    # The store can retain its scroll position on return from Android settings.
    for attempt in range(14):
        visible=nodes()
        for n in visible:
            if n.get("content-desc")==description:
                return n
        if attempt<3:
            adb("shell","input","swipe","500","560","500","1860","240")
        else:
            adb("shell","input","swipe","500","1860","500","560","300")
    screenshot("missing-store-card")
    raise AssertionError("Missing store button "+description+"; visible: "+str([(n.get("text"),n.get("content-desc")) for n in visible if n.get("text") or n.get("content-desc")]))

def wait_for_catalog():
    for attempt in range(3):
        try:
            wait_for(lambda n: has(n, "Signed catalog checked"), 28)
            return
        except AssertionError:
            if attempt < 2:
                click_text("Refresh")
    screenshot("catalog-unreachable")
    print(adb("logcat", "-d", "-s", "AfroSoftwareCatalog", "DnsResolver", "ConnectivityService")[-6000:], flush=True)
    raise AssertionError("Android could not load the public signed catalog after three checks.")

def launch(pkg):
    component=adb("shell","cmd","package","resolve-activity","--brief","-a","android.intent.action.MAIN","-c","android.intent.category.LAUNCHER",pkg).splitlines()[-1]
    assert component.startswith(pkg+"/"),"No launch activity for "+pkg
    print(adb("shell","am","start","-W","-f","0x10200000","-a","android.intent.action.MAIN","-c","android.intent.category.LAUNCHER","-n",component),flush=True)
    try:
        wait_for(lambda n:n.get("package")==pkg and (n.get("text") or n.get("content-desc")),75)
    except AssertionError:
        screenshot("failed-launch-"+pkg)
        print(adb("shell","dumpsys","activity","activities")[:3500],flush=True)
        print(adb("logcat","-b","crash","-d","-t","400")[-3500:],flush=True)
        raise
    time.sleep(1)
    assert adb("shell","pidof",pkg),pkg+" did not stay running"
    print("Launched",pkg,flush=True)

def install(pkg):
    result=adb("install","-r",str(folder/(pkg+".apk")),timeout=180)
    assert "Success" in result,result

def screenshot(name):
    out=Path("android-device-screens")
    out.mkdir(exist_ok=True)
    (out/(name+".png")).write_bytes(subprocess.check_output(["adb","exec-out","screencap","-p"]))

def device():
    adb("shell","wm","size","1080x2200")
    adb("shell","wm","density","300")
    assert "Success" in adb("install",str(folder/(store+".old.apk")))
    install(store)
    launch(store)
    check_version(store, next(app["code"] for app in apps if app["package"] == store))
    wait_for_catalog()
    store_button("Install ISPvu");screenshot("afrosoftware-store")
    # The user deliberately chooses an app. Android checks permission before handing it to Package Installer.
    tap(store_button("Install ISPvu"))
    click_text("Open settings")
    toggle=wait_for(lambda n:n.get("checkable")=="true" and n.get("package")=="com.android.settings")
    if toggle.get("checked")!="true":tap(toggle)
    adb("shell","input","keyevent","KEYCODE_BACK")
    install_button=wait_for(lambda n:n.get("text","").lower()=="install" and "packageinstaller" in n.get("package",""),90)
    tap(install_button)
    end=time.monotonic()+50
    while time.monotonic()<end:
        if isp in adb("shell","pm","list","packages",isp):break
        time.sleep(1)
    assert "package:" in adb("shell","pm","path",isp)
    # Returning a result can dismiss the installer immediately on some Android versions.
    next_action = wait_for(lambda n: n.get("content-desc") == "Open ISPvu" or
                           (n.get("text","").lower() == "done" and "packageinstaller" in n.get("package","")))
    tap(next_action)
    if next_action.get("content-desc") != "Open ISPvu":
        tap(store_button("Open ISPvu"))
    click_text("Run connection test")
    wait_for(lambda n:has(n,"Test complete"),100)
    wait_for(lambda n:has(n,"Mbps"));screenshot("ispvu-result");print("Passed ISPvu real transfer test",flush=True)
    adb("shell","input","keyevent","KEYCODE_HOME")
    launch(store)
    tap(wait_for(lambda n:n.get("class")=="android.widget.Button" and n.get("text","").lower()=="app store"))
    sync = "com.afrosoftware.desksync"
    sync_app = next(app for app in apps if app["package"] == sync)
    assert "Success" in adb("install", str(folder / (sync + ".old.apk")), timeout=180)
    check_version(sync, baselines[sync]["code"])
    if int(adb("shell", "getprop", "ro.build.version.sdk")) >= 33:
        adb("shell", "pm", "grant", store, "android.permission.POST_NOTIFICATIONS")
    adb("shell", "input", "keyevent", "KEYCODE_HOME")
    adb("shell", "am", "kill", store)
    # First start registered the same persisted job Android runs on unmetered networks.
    assert "Running job" in adb("shell", "cmd", "jobscheduler", "run", "-f", store, "120")
    end = time.monotonic() + 180
    while time.monotonic() < end:
        try:
            log = adb("shell", "dumpsys", "-t", "5", "notification", timeout=8)
        except subprocess.SubprocessError:
            time.sleep(3)
            continue
        if "pkg=" + store in log and "channel=app_updates" in log:
            break
        time.sleep(3)
    else:
        print(adb("logcat", "-d", "-s", "AfroSoftwareUpdates")[-4000:], flush=True)
        raise AssertionError("Background download did not post the update notification")
    adb("shell", "am", "start", "-a", store + ".OPEN_UPDATES", "-n", store + "/.MainActivity")
    button = store_button("Update DeskSync")
    assert button.get("text") == "Update", "The package was not already downloaded"
    tap(button)
    confirm=wait_for(lambda n:n.get("text","").lower() in ("install","update") and "packageinstaller" in n.get("package",""),90)
    tap(confirm)
    latest=sync_app["code"]
    end=time.monotonic()+60
    while time.monotonic()<end and not has_version(sync, latest):
        time.sleep(1)
    check_version(sync, latest)
    print(f"Background download, notification and confirmed DeskSync upgrade to versionCode {latest} passed", flush=True)
    assert_no_crashes()

def search_notes_in_store():
    launch(store)
    wait_for_catalog()
    tap(wait_for(lambda n: n.get("text") == "All apps"))
    tap(wait_for(lambda n: n.get("class") == "android.widget.EditText" and has(n, "Search the app catalog")))
    adb("shell", "input", "text", "LifeMan%sNotes")
    adb("shell", "input", "keyevent", "KEYCODE_ENTER")


def install_notes_from_store(release, action, needs_permission=False):
    tap(wait_for(lambda n: n.get("content-desc") == action + " LifeMan Notes"))
    if needs_permission:
        click_text("Open settings")
        toggle = wait_for(lambda n: n.get("checkable") == "true" and n.get("package") == "com.android.settings")
        if toggle.get("checked") != "true":
            tap(toggle)
        adb("shell", "input", "keyevent", "KEYCODE_BACK")
    confirm = wait_for(lambda n: n.get("text", "").lower() in ("install", "update") and
                       "packageinstaller" in n.get("package", ""), 90)
    tap(confirm)
    package = release["package"]
    end = time.monotonic() + 60
    while time.monotonic() < end and not has_version(package, release["code"]):
        time.sleep(1)
    check_version(package, release["code"])
    next_action = wait_for(lambda n: n.get("content-desc") == "Open LifeMan Notes" or
                           (n.get("text", "").lower() == "done" and "packageinstaller" in n.get("package", "")))
    if next_action.get("content-desc") != "Open LifeMan Notes":
        tap(next_action)
    return wait_for(lambda n: n.get("content-desc") == "Open LifeMan Notes")


def notes():
    package = "xyz.lifeman.notes"
    release = next(app for app in apps if app["package"] == package)
    adb("shell", "wm", "size", "1080x2200")
    adb("shell", "wm", "density", "300")
    assert not adb("shell", "pm", "list", "packages", package)
    install(store)
    search_notes_in_store()
    open_app = install_notes_from_store(release, "Install", needs_permission=True)
    screenshot("lifeman-notes-detected")
    tap(open_app)
    wait_for(lambda n: n.get("package") == package and has(n, "Sign in to LifeMan"), 75)
    screenshot("lifeman-notes-launched")
    print("Installed, detected and opened LifeMan Notes from the Suite.", flush=True)

    # Replace the fresh fixture with the previously released direct-download APK.
    # The package was absent before this test, and this fixture is never signed in.
    adb("shell", "input", "keyevent", "KEYCODE_HOME")
    assert "Success" in adb("uninstall", package)
    assert "Success" in adb("install", str(folder / (package + ".old.apk")))
    check_version(package, baselines[package]["code"])
    first_install = re.search(r"firstInstallTime=([^\n]+)", adb("shell", "dumpsys", "package", package)).group(1)
    search_notes_in_store()
    open_updated_app = install_notes_from_store(release, "Update")
    assert "firstInstallTime=" + first_install in adb("shell", "dumpsys", "package", package)
    screenshot("lifeman-notes-updated")
    tap(open_updated_app)
    wait_for(lambda n: n.get("package") == package and has(n, "Sign in to LifeMan"), 75)
    assert_no_crashes()
    print("Detected the earlier direct-download installation and updated it in place.", flush=True)


def applications():
    adb("shell","wm","size","1080x2200")
    adb("shell","wm","density","300")
    failed=[]
    installed = []
    upgraded = []
    skipped = []
    sdk = int(adb("shell", "getprop", "ro.build.version.sdk"))
    abis = set(adb("shell", "getprop", "ro.product.cpu.abilist").split(","))
    print("Device API", sdk, "ABIs", sorted(abis), flush=True)
    for app in apps:
        pkg=app["package"]
        if sdk < app["minSdk"] or (app["abis"] and abis.isdisjoint(app["abis"])):
            skipped.append(pkg)
            print("Incompatible with test device", pkg, app["abis"], flush=True)
            continue
        try:
            adb("shell","input","keyevent","KEYCODE_HOME")
            if pkg in baselines:
                assert "Success" in adb("install", str(folder / (pkg + ".old.apk")), timeout=180)
                check_version(pkg, baselines[pkg]["code"])
            install(pkg);launch(pkg)
            check_version(pkg, app["code"])
            installed.append(pkg)
            if pkg in baselines:
                upgraded.append(pkg)
            if pkg==voice:
                click_text("The listening room");wait_for(lambda n:has(n,"Page 1 of"));wait_for(lambda n:has(n,"Amara"));screenshot("voicepage-reader")
            if pkg=="com.afrosoftware.maildesk":
                wait_for(lambda n:has(n,"Connect a mailbox"));screenshot("maildesk-connect")
        except (AssertionError,subprocess.SubprocessError) as error:
            print(f"{pkg}: {error}",flush=True)
            screenshot("failure-"+pkg)
            failed.append(pkg)
    report = dict(api=sdk, abis=sorted(abis), installed=installed, upgraded=upgraded, skipped=skipped, failed=failed)
    out = Path("android-device-screens")
    out.mkdir(exist_ok=True)
    (out / "report.json").write_text(json.dumps(report, indent=2))
    print(json.dumps(report), flush=True)
    assert not failed,"Launch checks failed for "+", ".join(failed)
    launch(store);click_text("App store");store_button("Open ISPvu")
    assert_no_crashes()
    print("Passed installed-state detection and individual application launch checks.",flush=True)

def has_version(package, code):
    return re.search(rf"\bversionCode={code}\b", adb("shell", "dumpsys", "package", package)) is not None

def check_version(package, code):
    assert has_version(package, code), f"{package} did not report versionCode {code}"

def assert_no_crashes():
    crash=adb("logcat","-b","crash","-d","-t","1500")
    for app in apps:
        assert "Process: "+app["package"]+"," not in crash,app["name"]+" crashed"

if __name__=="__main__":
    check = sys.argv[1]
    try:
        {"fetch":fetch,"device":device,"notes":notes,"applications":applications}[check]()
    except (AssertionError, subprocess.SubprocessError):
        if check == "notes":
            screenshot("lifeman-notes-check-failed")
            print(adb("logcat", "-b", "crash", "-d", "-t", "350")[-6500:], flush=True)
        raise
