#!/usr/bin/env python3
"""Build .mcpb (MCP Bundle) packages for the dotnet-brainfuck-mcp server.

The release workflow extracts the standalone Native AOT executables from the
RID-specific tool packages first; this script then wraps the MCP executable
of each RID in an .mcpb bundle (manifest.json + server/<tool>[.exe] +
icon.png + LICENSE) so MCP clients that support bundles can install the
server without a .NET SDK. On platforms/architectures without a bundle the
manifest points at the `dnx dotnet-brainfuck-mcp` fallback instead.

The `initialize` / `tools/list` results captured from the host-RID
(linux-x64) executable are embedded as
`_meta.com.microsoft.windows.static_responses` in every bundle: the tool
definitions and serverInfo are platform-independent, so one capture serves
all RIDs. The linux-x64 bundle is unpacked again after packing and
smoke-tested against those static responses (plus one tool call).

Usage (release publish job, after standalone executables are extracted):

    python3 .github/scripts/build_mcpb.py \
        --tag v4.1.2 \
        --executables-dir artifacts/executables \
        --output-dir artifacts/mcpb \
        --mcpb-cli artifacts/mcpb-tools/mcpb

Usage (probe a single executable, e.g. the Windows AOT build on its own
runner, where no bundle exists yet):

    python3 .github/scripts/build_mcpb.py --probe path/to/dotnet-brainfuck-mcp.exe \
        [--expect-version 4.1.2]

Only the standard library is required. If Pillow or ImageMagick happens to
be available the bundled icon is resized to the recommended 512x512;
otherwise the repository icon is copied as-is (the mcpb validator only
warns about the size).
"""

import argparse
import json
import os
import queue
import re
import shutil
import struct
import subprocess
import sys
import threading
import zipfile
from pathlib import Path

TOOL = "dotnet-brainfuck-mcp"
# RID -> mcpb compatibility platform (OS-level; architecture is carried by
# the asset/bundle name, one bundle per RID).
RID_PLATFORMS = {
    "win-x64": "win32",
    "linux-x64": "linux",
    "osx-x64": "darwin",
    "osx-arm64": "darwin",
}
HOST_RID = "linux-x64"
HELLO_WORLD = (
    "++++++++[>++++[>++>+++>+++>+<<<<-]>+>+>->>+[<]<-]>>.>---.+++++++..+++.>>.<-.<.+++.------.--------.>>+.>++."
)
FALLBACK = "dnx dotnet-brainfuck-mcp"

REPO_ROOT = Path(__file__).resolve().parents[2]


def fail(message):
    print(f"::error::{message}", file=sys.stderr)
    sys.exit(1)


def probe_server(exe, call_tool=False):
    """Run initialize + tools/list (and optionally one brainfuck_run call)
    against the MCP server at *exe* over stdio; return the result objects.

    Every read is time-bounded, responses must carry the request id
    (server notifications are skipped), and the server must exit cleanly
    once stdin closes, so a wedged or crashing binary fails the probe
    instead of stalling or silently passing it.
    """
    requests = [
        {
            "jsonrpc": "2.0",
            "id": 1,
            "method": "initialize",
            "params": {
                "protocolVersion": "2025-06-18",
                "capabilities": {},
                "clientInfo": {"name": "build-mcpb-probe", "version": "1.0.0"},
            },
        },
        {"jsonrpc": "2.0", "method": "notifications/initialized"},
        {"jsonrpc": "2.0", "id": 2, "method": "tools/list", "params": {}},
    ]
    if call_tool:
        requests.append(
            {
                "jsonrpc": "2.0",
                "id": 3,
                "method": "tools/call",
                "params": {
                    "name": "brainfuck_run",
                    "arguments": {"source": HELLO_WORLD},
                },
            }
        )
    proc = subprocess.Popen(
        [str(exe)],
        stdin=subprocess.PIPE,
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
        text=True,
        encoding="utf-8",
        bufsize=1,
    )
    stderr_lines = []
    stdout_lines = queue.Queue()

    def drain_stderr():
        for line in proc.stderr:
            stderr_lines.append(line.rstrip())

    def drain_stdout():
        for line in proc.stdout:
            stdout_lines.put(line)
        stdout_lines.put(None)

    stderr_thread = threading.Thread(target=drain_stderr, daemon=True)
    stdout_thread = threading.Thread(target=drain_stdout, daemon=True)
    stderr_thread.start()
    stdout_thread.start()

    def diagnostics():
        stderr_thread.join(timeout=2)
        return f"stderr: {stderr_lines}"

    results = {}
    failure = None
    try:
        for request in requests:
            try:
                proc.stdin.write(json.dumps(request, separators=(",", ":")) + "\n")
                proc.stdin.flush()
            except (BrokenPipeError, OSError) as error:
                failure = f"{exe} stdin closed while sending {request['method']}: {error}; {diagnostics()}"
                break
            if "id" not in request:
                continue
            while True:
                try:
                    line = stdout_lines.get(timeout=30)
                except queue.Empty:
                    failure = (
                        f"{exe} did not answer id={request['id']} within 30s; "
                        f"{diagnostics()}"
                    )
                    break
                if line is None:
                    failure = (
                        f"{exe} closed stdout waiting for id={request['id']}; "
                        f"{diagnostics()}"
                    )
                    break
                response = json.loads(line)
                if response.get("id") != request["id"]:
                    continue  # server-initiated notification; keep waiting
                if "error" in response:
                    failure = f"{exe} returned an error for id={request['id']}: {response['error']}"
                else:
                    results[request["id"]] = response["result"]
                break
            if failure:
                break
    finally:
        try:
            proc.stdin.close()
        except Exception:
            pass
        try:
            proc.wait(timeout=10)
        except subprocess.TimeoutExpired:
            proc.kill()
            proc.wait(timeout=10)
            if failure is None:
                failure = f"{exe} did not exit within 10s of stdin closing; {diagnostics()}"
    if failure is None and proc.returncode != 0:
        failure = f"{exe} exited with code {proc.returncode}; {diagnostics()}"
    if failure is not None:
        fail(failure)
    return results


def check_probe(exe, initialize, tools_list, expect_version=None):
    server_info = initialize.get("serverInfo", {})
    if server_info.get("name") != TOOL:
        fail(f"{exe}: serverInfo.name is {server_info.get('name')!r}, expected {TOOL!r}")
    if expect_version is not None and server_info.get("version") != expect_version:
        fail(
            f"{exe}: serverInfo.version is {server_info.get('version')!r}, "
            f"expected {expect_version!r} (from the release tag)"
        )
    tool_names = [tool.get("name") for tool in tools_list.get("tools", [])]
    if tool_names != ["brainfuck_run", "brainfuck_step", "brainfuck_state"]:
        fail(f"{exe}: tools/list returned {tool_names}, expected brainfuck_run/brainfuck_step/brainfuck_state")
    return server_info


def check_hello_world(exe, call_result):
    structured = call_result.get("structuredContent") or {}
    if structured.get("status") != "completed" or structured.get("outputText") != "Hello World!\n":
        fail(f"{exe}: brainfuck_run Hello World failed: {call_result}")


def png_size(path):
    with open(path, "rb") as f:
        header = f.read(24)
    if len(header) < 24 or header[:8] != b"\x89PNG\r\n\x1a\n":
        fail(f"{path} is not a PNG file")
    width, height = struct.unpack(">II", header[16:24])
    return width, height


def stage_icon(source, dest):
    """Copy the icon to *dest*, resized to 512x512 when a resizer is at
    hand (Pillow, then ImageMagick); return the staged (width, height)."""
    try:
        from PIL import Image

        with Image.open(source) as image:
            image.resize((512, 512), Image.LANCZOS).save(dest, format="PNG")
        return 512, 512
    except ImportError:
        pass
    for command in (["magick"], ["convert"]):
        exe = shutil.which(command[0])
        if exe:
            result = subprocess.run(
                [exe, str(source), "-strip", "-resize", "512x512!", str(dest)],
                capture_output=True,
                text=True,
                encoding="utf-8",
            )
            if result.returncode == 0 and dest.is_file():
                return png_size(dest)
            print(f"Icon resize with {command[0]} failed: {result.stderr.strip()}")
    shutil.copy2(source, dest)
    return png_size(dest)


def build_manifest(rid, version, server_json, initialize, tools_list, icon_size):
    ext = ".exe" if rid == "win-x64" else ""
    entry_point = f"server/{TOOL}{ext}"
    description = (
        f"{server_json['description']} "
        f"On platforms or architectures without a bundle, run `{FALLBACK}` instead."
    )
    instructions = initialize.get("instructions") or server_json["description"]
    long_description = (
        f"{instructions}\n\n"
        f"This bundle contains the native {rid} build of {TOOL} and needs no "
        f".NET SDK. If this bundle does not match your platform or "
        f"architecture, run `{FALLBACK}` instead (requires the .NET SDK), "
        f"which selects the matching build automatically."
    )
    return {
        "$schema": "https://raw.githubusercontent.com/modelcontextprotocol/mcpb/main/dist/mcpb-manifest-v0.3.schema.json",
        "manifest_version": "0.3",
        "name": TOOL,
        "display_name": initialize["serverInfo"].get("title") or TOOL,
        "version": version,
        "description": description,
        "long_description": long_description,
        "author": {
            "name": "Esolang-NET",
            "url": "https://github.com/Esolang-NET",
        },
        "repository": {
            "type": "git",
            "url": "https://github.com/Esolang-NET/Brainfuck.git",
        },
        "homepage": "https://github.com/Esolang-NET/Brainfuck",
        "documentation": "https://github.com/Esolang-NET/Brainfuck/blob/main/Interpreter.Mcp/README.md",
        "support": "https://github.com/Esolang-NET/Brainfuck/issues",
        "icon": "icon.png",
        "icons": [{"src": "icon.png", "size": f"{icon_size[0]}x{icon_size[1]}"}],
        "server": {
            "type": "binary",
            "entry_point": entry_point,
            "mcp_config": {
                "command": "${__dirname}/" + entry_point,
                "args": [],
                "env": {},
            },
        },
        "tools": [
            {"name": tool["name"], "description": tool["description"]}
            for tool in tools_list["tools"]
        ],
        "tools_generated": False,
        "keywords": ["brainfuck", "esolang", "mcp", "dotnet"],
        "license": "MIT",
        "compatibility": {"platforms": [RID_PLATFORMS[rid]]},
        "_meta": {
            "com.microsoft.windows": {
                "static_responses": {
                    "initialize": initialize,
                    "tools/list": tools_list,
                }
            }
        },
    }


def run_mcpb(mcpb_cli, args):
    # mcpb.cli targets net8.0; the release runner installs newer SDKs only,
    # so allow rolling forward to the installed major version.
    env = dict(os.environ, DOTNET_ROLL_FORWARD="LatestMajor")
    result = subprocess.run(
        [str(mcpb_cli), *args], capture_output=True, text=True, encoding="utf-8", env=env
    )
    output = (result.stdout + result.stderr).strip()
    if output:
        print(output)
    if result.returncode != 0:
        fail(f"mcpb {' '.join(args)} failed with exit code {result.returncode}")


def fix_executable_bit(bundle, entry_point):
    """Restore the executable bit on the bundle entry point.

    mcpb.cli 0.3.5 `pack` writes every entry as 0644, which would leave
    the linux/darwin server binary non-executable after unpacking. The
    bundle is a plain zip, so rewrite it with the entry point marked
    0755 (contents unchanged) and let the caller re-verify the result.
    """
    tmp = bundle.with_suffix(".mcpb.tmp")
    with zipfile.ZipFile(bundle) as zin, zipfile.ZipFile(
        tmp, "w", compression=zipfile.ZIP_DEFLATED
    ) as zout:
        for info in zin.infolist():
            new_info = zipfile.ZipInfo(info.filename, date_time=info.date_time)
            new_info.compress_type = zipfile.ZIP_DEFLATED
            new_info.create_system = 3  # Unix, so external_attr carries the mode
            if info.is_dir():
                mode = 0o40755
            elif info.filename == entry_point:
                mode = 0o100755
            else:
                mode = 0o100644
            new_info.external_attr = mode << 16
            zout.writestr(new_info, zin.read(info.filename))
    tmp.replace(bundle)


def smoke_test_bundle(bundle, staging_root):
    """Unpack the host-RID bundle and check the executable answers exactly
    as the embedded static responses promise, plus one tool call."""
    unpack_dir = staging_root / "smoke-unpacked"
    if unpack_dir.exists():
        shutil.rmtree(unpack_dir)
    unpack_dir.mkdir(parents=True)
    with zipfile.ZipFile(bundle) as zf:
        names = zf.namelist()
        expected = {"manifest.json", f"server/{TOOL}", "icon.png", "LICENSE"}
        if set(names) != expected or len(names) != len(expected):
            fail(f"{bundle}: contents {sorted(names)} != expected {sorted(expected)}")
        zf.extractall(unpack_dir)
    exe = unpack_dir / "server" / TOOL
    exe.chmod(0o755)
    manifest = json.loads((unpack_dir / "manifest.json").read_text(encoding="utf-8"))
    static = manifest["_meta"]["com.microsoft.windows"]["static_responses"]
    results = probe_server(exe, call_tool=True)
    if results[1] != static["initialize"]:
        fail(f"{bundle}: live initialize differs from the static response")
    if results[2] != static["tools/list"]:
        fail(f"{bundle}: live tools/list differs from the static response")
    check_hello_world(bundle, results[3])
    print(f"Smoke test passed for {bundle}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--tag", help="release tag, e.g. v4.1.2 (build mode)")
    parser.add_argument(
        "--executables-dir",
        type=Path,
        help="directory holding <tool>-<tag>-<rid>[.exe] standalone executables",
    )
    parser.add_argument("--output-dir", type=Path, help="directory for the .mcpb assets")
    parser.add_argument(
        "--staging-dir",
        type=Path,
        default=Path("artifacts/mcpb-staging"),
        help="scratch directory for per-RID bundle staging",
    )
    parser.add_argument("--mcpb-cli", type=Path, help="path to the pinned mcpb CLI")
    parser.add_argument("--icon", type=Path, default=REPO_ROOT / "icon.png")
    parser.add_argument("--license", type=Path, default=REPO_ROOT / "LICENSE")
    parser.add_argument(
        "--server-json",
        type=Path,
        default=REPO_ROOT / "Interpreter.Mcp" / ".mcp" / "server.json",
    )
    parser.add_argument("--probe", type=Path, help="probe one executable and exit")
    parser.add_argument("--expect-version", help="expected serverInfo.version for --probe")
    args = parser.parse_args()

    if args.probe:
        results = probe_server(args.probe, call_tool=True)
        server_info = check_probe(
            args.probe, results[1], results[2], expect_version=args.expect_version
        )
        check_hello_world(args.probe, results[3])
        print(
            f"Probe passed for {args.probe}: "
            f"{server_info['name']} {server_info.get('version')}, "
            f"tools={[t['name'] for t in results[2]['tools']]}"
        )
        return

    if not (args.tag and args.executables_dir and args.output_dir and args.mcpb_cli):
        parser.error("build mode requires --tag, --executables-dir, --output-dir and --mcpb-cli")
    tag = args.tag
    if not re.fullmatch(r"v[0-9][^/\s]*", tag):
        fail(f"Release tag must look like v<version>, got: {tag}")
    version = tag[1:]

    server_json = json.loads(args.server_json.read_text(encoding="utf-8"))
    if server_json.get("version") != version:
        fail(
            f"server.json version {server_json.get('version')!r} != tag version "
            f"{version!r}; bump server.json with the release version first"
        )

    executables = {}
    for rid in RID_PLATFORMS:
        ext = ".exe" if rid == "win-x64" else ""
        exe = args.executables_dir / f"{TOOL}-{tag}-{rid}{ext}"
        if not exe.is_file() or exe.stat().st_size == 0:
            fail(f"Standalone executable missing or empty: {exe}")
        executables[rid] = exe

    # Capture the static responses once from the host-RID executable; they
    # are platform-independent and shared by every bundle.
    host_exe = executables[HOST_RID]
    host_exe.chmod(0o755)
    results = probe_server(host_exe)
    initialize, tools_list = results[1], results[2]
    check_probe(host_exe, initialize, tools_list, expect_version=version)

    if args.staging_dir.exists():
        shutil.rmtree(args.staging_dir)
    args.output_dir.mkdir(parents=True, exist_ok=True)

    # Stage the icon once so every bundle carries identical bytes.
    args.staging_dir.mkdir(parents=True, exist_ok=True)
    staged_icon = args.staging_dir / "icon.png"
    icon_size = stage_icon(args.icon, staged_icon)

    bundles = []
    for rid in RID_PLATFORMS:
        ext = ".exe" if rid == "win-x64" else ""
        stage = args.staging_dir / rid
        (stage / "server").mkdir(parents=True)
        shutil.copy2(staged_icon, stage / "icon.png")
        manifest = build_manifest(
            rid, version, server_json, initialize, tools_list, icon_size
        )
        (stage / "manifest.json").write_text(
            json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8"
        )
        staged_exe = stage / "server" / f"{TOOL}{ext}"
        shutil.copy2(executables[rid], staged_exe)
        if not ext:
            staged_exe.chmod(0o755)
        shutil.copy2(args.license, stage / "LICENSE")

        run_mcpb(args.mcpb_cli, ["validate", str(stage / "manifest.json")])
        bundle = args.output_dir / f"{TOOL}-{tag}-{rid}.mcpb"
        if bundle.exists():
            bundle.unlink()
        run_mcpb(args.mcpb_cli, ["pack", str(stage), str(bundle)])
        if not bundle.is_file() or bundle.stat().st_size == 0:
            fail(f"mcpb pack did not produce {bundle}")
        # Windows ignores Unix mode bits, but mark the entry point
        # executable there too so every bundle is uniform.
        fix_executable_bit(bundle, f"server/{TOOL}{ext}")
        # The rewritten zip must still be readable as a bundle.
        run_mcpb(args.mcpb_cli, ["info", str(bundle)])
        # The packed bundle must contain exactly the staged files, with the
        # executable bit preserved on non-Windows entry points.
        with zipfile.ZipFile(bundle) as zf:
            infos = {info.filename: info for info in zf.infolist()}
        expected = {"manifest.json", f"server/{TOOL}{ext}", "icon.png", "LICENSE"}
        if set(infos) != expected or len(infos) != len(expected):
            fail(f"{bundle}: contents {sorted(infos)} != expected {sorted(expected)}")
        mode = infos[f"server/{TOOL}{ext}"].external_attr >> 16
        if not mode & 0o111:
            fail(f"{bundle}: server/{TOOL}{ext} lost its executable bit (mode {oct(mode)})")
        bundles.append(bundle)
        print(f"Packed {bundle} ({bundle.stat().st_size} bytes)")

    if len(bundles) != len(RID_PLATFORMS):
        fail(f"Expected {len(RID_PLATFORMS)} .mcpb bundles, built {len(bundles)}")

    smoke_test_bundle(
        args.output_dir / f"{TOOL}-{tag}-{HOST_RID}.mcpb", args.staging_dir
    )


if __name__ == "__main__":
    main()
