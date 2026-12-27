"""Exercise the extracted ZIP with the official Codex CLI. No account, prompt or user profile."""
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import zipfile

root = Path(__file__).resolve().parents[1]
build = root / "build"
build.mkdir(exist_ok=True)
manifest = json.loads((root / "plugin/manifest.json").read_text(encoding="utf-8-sig"))
version = manifest["version"]
assert manifest["display_name"] == "Make Five Hours Great Again"
panel = "MakeFiveHoursGreatAgain.exe"
stem = "Make-Five-Hours-Great-Again-" + version
archive = root / (stem + "-Windows.zip")
cli_path = shutil.which("codex.exe")
if not cli_path or build in Path(cli_path).resolve().parents:
    raise RuntimeError("Use the official Codex CLI on PATH, outside the build directory")
plugin_id = "codex-autopilot@autopilot-local"
rel = "market/plugins/codex-autopilot/"
with tempfile.TemporaryDirectory(prefix="插件 验证-", dir=build) as folder:
    base = Path(folder)
    home = base / "home"
    home.mkdir()
    env = dict(os.environ, CODEX_HOME=str(home), CODEX_SQLITE_HOME=str(home))
    for key in ("OPENAI_API_KEY", "CODEX_API_KEY", "OPENAI_BASE_URL"):
        env.pop(key, None)
    with zipfile.ZipFile(archive) as z:
        members = z.namelist()
        assert not z.testzip() and len(members) == len(set(members))
        assert set(n for n in members if n.lower().endswith(".exe")) == {
            panel, "CodexBridge.exe", rel + "server/" + panel, rel + "server/CodexBridge.exe"
        }
        assert all(name.isascii() for name in members)
        for name in ("Quick Start.txt", "Plugin Guide.txt", "NOTICE.md"):
            doc = z.read(name).decode("utf-8-sig")
            assert not any("\u4e00" <= c <= "\u9fff" for c in doc), name
        assert (".\\" + panel + " --demo") in z.read("Quick Start.txt").decode("utf-8-sig")
        assert stem + "-MCP.mcpb" in members
        guide = z.read("Languages.txt").decode("utf-8-sig")
        languages = json.loads((root / "locales/index.json").read_text(encoding="utf-8-sig"))
        for code, native in languages:
            assert native in guide and (".\\" + panel + " --demo --lang=" + code) in guide, code
        print("OK English filenames, guides and offline instructions in", len(languages), "languages")
        for name in ("CodexBridge.exe", panel):
            assert z.read(name) == z.read(rel + "server/" + name)
        for line in z.read("SHA256SUMS.txt").decode("utf-8-sig").splitlines():
            digest, name = line.split("  ", 1)
            assert hashlib.sha256(z.read(name)).hexdigest() == digest
        mapping = {
            "market/.agents/plugins/marketplace.json": "marketplace.json",
            rel + "plugin.json": "plugin.json",
            rel + "mcp.json": "mcp.json",
        }
        for name, source in mapping.items():
            assert z.read(name) == (root / "plugin" / source).read_bytes()
        for name in members:
            if name.startswith("market/"):
                if not (base / name).resolve().is_relative_to(base / "market"):
                    raise ValueError("Invalid market path")
                z.extract(name, base)
    print("OK declarative market, two distinct executables and matching hashes")
    def cli(*args):
        return subprocess.run([cli_path, "plugin", *args], cwd=base, env=env, timeout=60,
                              capture_output=True, check=True).stdout.decode("utf-8-sig")
    result = json.loads(cli("marketplace", "add", str(base / "market"), "--json"))
    assert result["marketplaceName"] == "autopilot-local"
    assert Path(result["installedRoot"].removeprefix("\\\\?\\")).resolve() == (base / "market").resolve()
    try:
        for _ in range(2):
            result = json.loads(cli("add", plugin_id, "--json"))
            assert result["pluginId"] == plugin_id and result["version"] == version
        print("OK CLI registration and reinstall", version)
        cached = [p for p in (home / "plugins/cache/autopilot-local").rglob("CodexBridge.exe")]
        print("Cached bridges", [str(p.relative_to(home)) for p in cached])
        assert cached and all(p.read_bytes() == (base / rel / "server/CodexBridge.exe").read_bytes() for p in cached)
        assert not (home / "auth.json").exists()
        subprocess.run([sys.executable, str(root / "tests/probe_plugin.py"), str(home)],
                       cwd=root, env=env, check=True, timeout=60)
    finally:
        cli("remove", plugin_id)
        cli("marketplace", "remove", "autopilot-local")
        print("OK removal from isolated test profile")
