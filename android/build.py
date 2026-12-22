import os
from pathlib import Path
import subprocess
import zipfile

root = Path(__file__).resolve().parent
sdk = Path(os.environ["ANDROID_HOME"])
jdk = Path(os.environ["JAVA_HOME"]) / "bin"
tools = sdk / "build-tools" / "35.0.0"
platform = sdk / "platforms" / "android-35" / "android.jar"
build = root / "build"
for directory in ("classes", "dex"):
    (build / directory).mkdir(parents=True, exist_ok=True)

def run(*args):
    subprocess.run([str(x) for x in args], check=True)

run(tools / "aapt2.exe", "compile", "--dir", root / "res", "-o", build / "resources.zip")
run(tools / "aapt2.exe", "link", "-o", build / "base.apk", "--manifest", root / "AndroidManifest.xml",
    "-I", platform, build / "resources.zip")
run(jdk / "javac.exe", "-encoding", "UTF-8", "-source", "8", "-target", "8", "-classpath", platform,
    "-d", build / "classes", *root.joinpath("src").rglob("*.java"))
run(jdk / "java.exe", "-cp", tools / "lib/d8.jar", "com.android.tools.r8.D8", "--lib", platform,
    "--min-api", "29", "--output", build / "dex", *build.joinpath("classes").rglob("*.class"))
with zipfile.ZipFile(build / "base.apk") as src, zipfile.ZipFile(build / "unsigned.apk", "w") as out:
    for info in src.infolist():
        out.writestr(info, src.read(info.filename))
    out.write(build / "dex/classes.dex", "classes.dex", compress_type=zipfile.ZIP_DEFLATED)
run(tools / "zipalign.exe", "-f", "4", build / "unsigned.apk", build / "aligned.apk")
print("Aligned APK ready. Sign it with your own key using apksigner.")
