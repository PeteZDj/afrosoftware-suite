"""Exercise the released APKs, including Android's installer handoff."""
import base64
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
store = "com.afrosoftware.suite"
isp = "com.afrosoftware.ispvu"
voice = "com.afrosoftware.voicepage"

def download(url):
    request=urllib.request.Request(url,headers={"User-Agent":"AfroSoftware-Android-QA/1.0 (+https://afrosoftware.com/software)"})
    return urllib.request.urlopen(request,timeout=90)

def fetch():
    with download("https://afrosoftware.com/downloads/android/catalog.json") as source:
        manifest=json.load(source)
    payload = base64.b64decode(manifest["payload"], validate=True)
    (folder/"payload").write_bytes(payload)
    (folder/"sig").write_bytes(base64.b64decode(manifest["signature"], validate=True))
    subprocess.run(["openssl","dgst","-sha256","-verify",str(root/"android/src/main/assets/release-public.pem"),"-signature",str(folder/"sig"),str(folder/"payload")],check=True)
    live = json.loads(payload)
    assert live["channel"] == "afrosoftware-android-v1" and live["apps"] == apps
    with download("https://afrosoftware.com/downloads/android/com.afrosoftware.suite/2/AfroSoftware-1.0.1.apk") as source:
        baseline=source.read(12_000_000)
    assert hashlib.sha256(baseline).hexdigest()=="21affed2932e4ac73b4d3b4fc44ce81df484833d33c3e15cc1f403808b44b961"
    (folder/"old-store.apk").write_bytes(baseline)
    for app in apps:
        target = folder/(app["package"]+".apk")
        with download(app["url"]) as src, target.open("wb") as out:
            while data := src.read(1024*1024):
                out.write(data)
        with target.open("rb") as data:
            assert hashlib.file_digest(data,"sha256").hexdigest() == app["sha256"]
        assert target.stat().st_size == app["bytes"]
        print("Verified",app["name"],app["version"],flush=True)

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
    assert "Success" in adb("install",str(folder/"old-store.apk"))
    launch(store)
    wait_for(lambda n:n.get("class")=="android.webkit.WebView",60)
    tap(wait_for(lambda n:n.get("content-desc")=="Website options"))
    click_text("Games")
    wait_for(lambda n:n.get("class")=="android.webkit.WebView",50)
    wait_for(lambda n:has(n,"games") and n.get("class") not in ("android.widget.PopupWindow",),65)
    click_text("App store")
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
    tap(wait_for(lambda n:n.get("text","").lower()=="done" and "packageinstaller" in n.get("package","")))
    tap(store_button("Open ISPvu"));click_text("Run connection test")
    wait_for(lambda n:has(n,"Test complete"),100)
    wait_for(lambda n:has(n,"Mbps"));screenshot("ispvu-result");print("Passed ISPvu real transfer test",flush=True)
    adb("shell","input","keyevent","KEYCODE_HOME")
    launch(store)
    tap(wait_for(lambda n:n.get("class")=="android.widget.Button" and n.get("text","").lower()=="app store"))
    tap(store_button("Update AfroSoftware"))
    confirm=wait_for(lambda n:n.get("text","").lower() in ("install","update") and "packageinstaller" in n.get("package",""),90)
    tap(confirm)
    latest=next(app["code"] for app in apps if app["package"]==store)
    end=time.monotonic()+60
    while time.monotonic()<end and f"versionCode={latest} " not in adb("shell","dumpsys","package",store):
        time.sleep(1)
    assert f"versionCode={latest} " in adb("shell","dumpsys","package",store)
    print(f"Android installed the store update, versionCode={latest}.",flush=True)
    # Wait for the external installer to finish before reopening the replaced process.
    try:
        done=wait_for(lambda n:n.get("text","").lower()=="done" and "packageinstaller" in n.get("package",""),15)
        tap(done)
    except AssertionError:
        pass  # Some Android builds leave the installer automatically after a self-update.
    adb("shell","input","keyevent","KEYCODE_HOME")
    adb("shell","am","force-stop",store)
    launch(store);click_text("App store");store_button("Open ISPvu");screenshot("afrosoftware-store")
    print("Passed the store's own signed update through Android Package Installer.",flush=True)
    assert_no_crashes()

def applications():
    adb("shell","wm","size","1080x2200")
    adb("shell","wm","density","300")
    failed=[]
    for app in apps:
        pkg=app["package"]
        try:
            adb("shell","input","keyevent","KEYCODE_HOME")
            install(pkg);launch(pkg)
            if pkg==voice:
                click_text("The listening room");wait_for(lambda n:has(n,"Page 1 of"));wait_for(lambda n:has(n,"Amara"));screenshot("voicepage-reader")
            if pkg=="com.afrosoftware.maildesk":
                wait_for(lambda n:has(n,"Connect a mailbox"));screenshot("maildesk-connect")
        except (AssertionError,subprocess.SubprocessError) as error:
            print(f"{pkg}: {error}",flush=True)
            screenshot("failure-"+pkg)
            failed.append(pkg)
    assert not failed,"Launch checks failed for "+", ".join(failed)
    launch(store);click_text("App store");store_button("Open ISPvu")
    assert_no_crashes()
    print("Passed installed-state detection and individual application launch checks.",flush=True)

def assert_no_crashes():
    crash=adb("logcat","-b","crash","-d","-t","1500")
    for app in apps:
        assert "Process: "+app["package"]+"," not in crash,app["name"]+" crashed"

if __name__=="__main__":
    {"fetch":fetch,"device":device,"applications":applications}[sys.argv[1]]()
