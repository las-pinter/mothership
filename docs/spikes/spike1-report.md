# Spike 1 report: Unity Editor on the GPU in the sandbox

Date: 2026-11-30. Branch: `spike1`. Container: `mothership` (Ubuntu 24.04, agent uid 1000,
CapEff 0, default-deny outbound firewall).

**Outcome: blocked at step 1.** The GPU is passed through, but the image has no Vulkan
loader, no X server, no desktop and no Unity runtime libraries. Installing any of them needs
root (`apt-get`), and the Ubuntu package mirrors are blocked by the firewall. Per the spike's
rules the work stopped there; nothing was bypassed. The Unity 6 LTS Editor was downloaded
and unpacked into `/opt/unity`, since that needs neither root nor a blocked host.

`docs/` did not exist before this spike; this file creates `docs/spikes/`.

## Results

| item | result | evidence |
|---|---|---|
| GPU visible to the container | PASS | `nvidia-smi`: `NVIDIA GeForce RTX 4070`, driver 620.73.04, CUDA UMD 13.5, 12282 MiB. `/dev/nvidia0`, `/dev/nvidiactl`, `/dev/nvidia-modeset`, `/dev/dri/card1`, `/dev/dri/renderD128` present. `NVIDIA_DRIVER_CAPABILITIES=all`. |
| NVIDIA Vulkan ICD injected | PASS | `/etc/vulkan/icd.d/nvidia_icd.json` → `libGLX_nvidia.so.0`, `api_version 1.4.357`. `libGLX_nvidia.so.0`, `libEGL_nvidia.so.0`, `libnvidia-glcore.so` in `ldconfig -p`. |
| Vulkan sees the RTX 4070 (`vulkaninfo --summary`) | NOT TESTED (blocked) | `vulkaninfo` is not installed, and there is no Vulkan loader: `ldconfig -p \| grep libvulkan` is empty. `vulkan-tools` and `libvulkan1` need `apt-get` (root) from `archive.ubuntu.com` (blocked). No compiler (`gcc`, `cc`, `make`, `cmake` missing) to build the loader from source. |
| Unity Hub installed | NO (blocked) | Hub downloads come from `hub-dist.unity3d.com`: BLOCKED. The Hub `.deb`/apt repo also needs root. Not required for the spike: the Editor was installed directly (next row). |
| Unity 6 LTS Editor installed | PASS | 6000.3.10f1 (changeset `e35f0c77bd8e`) from the Hub release feed `https://public-cdn.cloud.unity3d.com/hub/prod/releases-linux.json`, downloaded from `download.unity3d.com`, `md5sum -c` → `OK`, unpacked to `/opt/unity/editors/6000.3.10f1` (8.1 GB). The 4.4 GB tarball is kept in `/opt/unity/downloads` and can be deleted. |
| Editor can start | NO (blocked) | `Unity -version` → `error while loading shared libraries: libGL.so.1`. 17 libraries missing, see "Editor runtime libraries" below. |
| Streamed desktop (KasmVNC) | NO (blocked) | KasmVNC 1.5.2 noble `.deb` downloads from GitHub, but `Xkasmvnc` is missing 10 shared libraries (`libpng16`, `libunwind`, `libpixman-1`, `libXfont2`, `libXau`, `libxshmfence`, `libXdmcp`, `libGL`, `libgbm`, `libfreetype`), and the package depends on `xauth`, `x11-xkb-utils`, `xkb-data`, `ssl-cert` and 8 Perl modules. All come from the Ubuntu archive (blocked) and install with root. |
| Streamed desktop (Selkies fallback) | NOT TRIED | Needs an X server (Xvfb or similar), which has the same apt/root problem as KasmVNC. |
| Editor on GPU, screenshot, device name in log | NOT REACHED | Depends on the three rows above. |
| License activation | NOT REACHED | See "Licence steps" for what a person will need to do later. |

## Editor runtime libraries

`ldd /opt/unity/editors/6000.3.10f1/Editor/Unity | grep 'not found'`:

`libGL.so.1`, `libX11.so.6`, `libXcursor.so.1`, `libXrandr.so.2`, `libatk-1.0.so.0`,
`libcairo-gobject.so.2`, `libcairo.so.2`, `libfontconfig.so.1`, `libgdk-3.so.0`,
`libgdk_pixbuf-2.0.so.0`, `libgio-2.0.so.0`, `libglib-2.0.so.0`, `libgobject-2.0.so.0`,
`libgtk-3.so.0`, `libharfbuzz.so.0`, `libpango-1.0.so.0`, `libpangocairo-1.0.so.0`.

`libgtk-3-0t64` and `libgl1` pull in all of these. Unity also loads `libvulkan.so.1`
at run time (`dlopen`, so `ldd` does not list it); `libvulkan1` provides it.

## Blocked hostnames

Probed with `scripts/denied-hosts.sh <host>` (any HTTPS answer = OK):

| host | needed for | status |
|---|---|---|
| `archive.ubuntu.com` | every apt package (Vulkan loader, vulkan-tools, X, desktop, Unity libs) | BLOCKED |
| `security.ubuntu.com` | apt security updates | BLOCKED |
| `hub-dist.unity3d.com` | Unity Hub download | BLOCKED |
| `services.api.unity.com` | Unity release API (the Hub uses it; the CDN feed worked instead) | BLOCKED |
| `sdk.lunarg.com` | Vulkan SDK (alternative source of `vulkaninfo`) | BLOCKED |
| `codeload.github.com` | in the allowlist, but probe fails (GitHub source tarballs) | BLOCKED |
| `api.nuget.org` | in the allowlist, but probe fails | BLOCKED |
| `cdn.unity.com` | probed, not needed so far | NO DNS |

Reachable and used: `public-cdn.cloud.unity3d.com`, `download.unity3d.com`, `github.com`,
`api.github.com`, `release-assets.githubusercontent.com`.

`codeload.github.com` and `api.nuget.org` are listed in `allowlist.txt` but fail the probe.
That suggests stale resolved addresses: run `scripts/run-sandbox.sh firewall-refresh`
and probe again.

## Needs root

| what | why |
|---|---|
| `apt-get install` of any package | The agent has no capabilities and no sudo. `dpkg -x` into a user directory works for single files, but the dependency tree is large and comes from a blocked host. |

## Commands that worked

```bash
nvidia-smi
cat /etc/vulkan/icd.d/nvidia_icd.json
ldconfig -p | grep -Ei 'libvulkan|libGLX_nvidia|libEGL_nvidia'
bash scripts/denied-hosts.sh <host> ...

# Unity release feed (no Hub needed)
curl -sS -o rel.json https://public-cdn.cloud.unity3d.com/hub/prod/releases-linux.json

# Unity 6 LTS Editor into the persistent volume
mkdir -p /opt/unity/downloads && cd /opt/unity/downloads
curl -fsS --retry 3 -C - -o Unity-6000.3.10f1.tar.xz \
  https://download.unity3d.com/download_unity/e35f0c77bd8e/LinuxEditorInstaller/Unity.tar.xz
echo "d575da705f9f8d9d6bc4bf70546eca04  Unity-6000.3.10f1.tar.xz" | md5sum -c -
mkdir -p /opt/unity/editors/6000.3.10f1
tar -xJf Unity-6000.3.10f1.tar.xz -C /opt/unity/editors/6000.3.10f1

# KasmVNC inspection (no install)
curl -fsSL -o kasmvnc.deb \
  https://github.com/kasmtech/KasmVNC/releases/download/v1.5.2/kasmvncserver_ubuntu_noble_1.5.2_amd64.deb
dpkg-deb -f kasmvnc.deb Depends
dpkg-deb -x kasmvnc.deb x && ldd x/usr/bin/Xkasmvnc | grep 'not found'
```

## Proposed changes (not applied: `.devcontainer/` is out of scope for the agent)

Install the system packages **at image build time**, when the network is open and the
build runs as root. That keeps the runtime firewall unchanged and needs no Ubuntu mirror
in the allowlist. Add to `.devcontainer/Containerfile`:

```dockerfile
# Vulkan loader + tools (GPU check), X server deps, Unity Editor runtime deps
RUN apt-get update && apt-get install -y --no-install-recommends \
      libvulkan1 vulkan-tools mesa-utils \
      libgtk-3-0t64 libnss3 libasound2t64 libgbm1 libgl1 libglu1-mesa \
      libxcursor1 libxrandr2 libxinerama1 libxi6 libxtst6 libxss1 libcap2 \
      libsecret-1-0 libnotify4 libcanberra-gtk3-module \
      xfce4 xfce4-terminal dbus-x11 x11-xserver-utils xdotool imagemagick \
    && rm -rf /var/lib/apt/lists/*

# KasmVNC (pin the version; it pulls its own deps through apt)
ARG KASMVNC_VER=1.5.2
RUN curl -fsSL -o /tmp/kasmvnc.deb \
      https://github.com/kasmtech/KasmVNC/releases/download/v${KASMVNC_VER}/kasmvncserver_ubuntu_noble_${KASMVNC_VER}_amd64.deb \
    && apt-get update && apt-get install -y /tmp/kasmvnc.deb \
    && rm -rf /tmp/kasmvnc.deb /var/lib/apt/lists/* \
    && usermod -aG ssl-cert agent
```

The library list for the Editor should be checked against the `ldd` output in the
next run (see "Editor runtime libraries"). KasmVNC's default web port is 8444;
start it bound to `127.0.0.1` with a password set by `kasmvncpasswd`.

Host access to the desktop: `run-sandbox.sh` publishes no ports today. Viewing the stream
from the host browser needs a loopback-only publish such as
`-p 127.0.0.1:8444:8444` in `run_container` plus `ALLOW_INPUT_TCP_PORTS=8444`.
That is a change to `scripts/` and is left to the owner.

`allowlist.txt`: no addition is needed for this spike if the packages are baked in.
Unity Hub needs `hub-dist.unity3d.com` only if the Hub is wanted; the Editor installs
without it. Run `firewall-refresh` for the two stale entries above.

## Licence steps (for later)

Not reached. When the Editor starts, a person must sign in once:

1. In the streamed desktop, start the Editor:
   `/opt/unity/editors/6000.3.10f1/Editor/Unity -projectPath /workspace/sandbox-empty`.
2. Choose "Sign in" and finish the Unity ID login in the browser window the Editor opens
   inside the desktop (or copy the URL to the host browser).
3. Pick the Personal licence (or the team's Pro seat) and accept the terms.
4. The licence file is written to `~/.local/share/unity3d/Unity/Unity_lic.ulf`, which lives
   on the `mothership-home` volume and survives container recreation.

Expect the licensing step to reach hosts not in the allowlist yet; probe them with
`scripts/denied-hosts.sh` when it happens.

## Recommendation

**Fallback now, retry after the image change.** The GPU passthrough and the NVIDIA
Vulkan ICD are in place, so the plan is likely to work once the image carries the Vulkan
loader, X, KasmVNC and the Editor libraries. Apply the Containerfile change above,
rebuild, recreate (the `/opt/unity` volume keeps the Editor), then rerun Spike 1 from
step 1. If the GPU path then fails, the fallback is Editor work on the host, with the
container used for code and headless (`-batchmode -nographics`) builds only.
