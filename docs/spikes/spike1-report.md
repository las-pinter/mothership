# Spike 1 report: Unity Editor on the GPU in the sandbox

Branch: `spike1`. Container: `mothership` (Ubuntu 24.04, agent uid 1000, CapEff 0,
default-deny outbound firewall). Editor: Unity 6000.3.10f1 LTS (`e35f0c77bd8e`) in
`/opt/unity/editors/6000.3.10f1`.

## Run 2 (2026-11-30, rebuilt image)

The image now carries the Vulkan loader, vulkan-tools, the Editor runtime libraries,
openbox, xterm and KasmVNC 1.5.0.

**Outcome: stopped at the licence gate, as planned.** Vulkan sees the RTX 4070, the Editor has
every library it needs, KasmVNC serves an openbox desktop on `127.0.0.1:8444` with a
password, and a Vulkan app (`vkcube`) renders on the RTX 4070 onto that desktop. The Editor
starts on the desktop with `-force-vulkan` and stops at the "Unity Editor Software Terms"
dialog. A person must accept those terms and then sign in. The graphics device is created
after that gate, so the log has no device line yet.

### Results

| item | result | evidence |
|---|---|---|
| Vulkan sees the RTX 4070 | PASS | `vulkaninfo --summary`: one device, `GPU0 deviceName = NVIDIA GeForce RTX 4070`, `PHYSICAL_DEVICE_TYPE_DISCRETE_GPU`, `DRIVER_ID_NVIDIA_PROPRIETARY`, driver 620.73.04, apiVersion 1.4.357, loader 1.3.275. No software (llvmpipe) device listed. |
| Editor libraries | PASS, none missing | `ldd /opt/unity/editors/6000.3.10f1/Editor/Unity \| grep 'not found'` prints nothing. Nothing to add to the image. |
| Streamed desktop (KasmVNC) | PASS | KasmVNC 1.5.0, display `:1`, openbox session. The only listening TCP socket is `127.0.0.1:8444` (`/proc/net/tcp`: `0100007F:20FC`); the RFB port 5901 does not listen. HTTPS with a self-signed cert. `curl -k https://127.0.0.1:8444/` → `401` without credentials, `200` with them. |
| Vulkan presents on the streamed desktop | PASS | `vkcube` on `DISPLAY=:1`: `Selected GPU 0: NVIDIA GeForce RTX 4070, type: DiscreteGpu`, runs until killed, two framebuffer captures 1 s apart differ. Screenshot: `img/spike1-vkcube-kasmvnc.png`. |
| Editor starts on the desktop with `-force-vulkan` | PASS (to the licence gate) | `Unity -force-vulkan -createProject /workspace/sandbox/EmptyProject -logFile /workspace/sandbox/editor.log`. Log: `Unity Editor version: 6000.3.10f1 (e35f0c77bd8e)`, Licensing Client 1.17.4 started. The window `Unity Editor Software Terms` is mapped and active. Screenshot: `img/spike1-editor-terms.png`. |
| Empty project created and open | NOT REACHED | `-createProject` runs after the terms; `/workspace/sandbox/EmptyProject` does not exist yet. |
| Graphics device line in the Editor log | NOT REACHED | 0 matches for `vulkan\|GfxDevice\|Renderer:` in `editor.log`. The Editor stops at the terms dialog before it creates the graphics device. |
| Licence activation | STOPPED for a person | Licensing log: `Access token is unavailable`, `No ULF license found`, `Found 0 entitlement groups and 0 free entitlements`. Steps below. |

The screenshots below are not committed: Git LFS uploads go to
`github-cloud.s3.amazonaws.com`, which the sandbox firewall blocks. They are kept in the
container at `/workspace/mothership/docs/spikes/img/` (excluded through `.git/info/exclude`)
and can be copied out with
`docker cp mothership:/workspace/mothership/docs/spikes/img ./docs/spikes/`.

![Editor waiting at the terms dialog on the KasmVNC desktop](img/spike1-editor-terms.png)

![vkcube on the RTX 4070, presented to the KasmVNC desktop](img/spike1-vkcube-kasmvnc.png)

### KasmVNC: port and password

- Port: **8444**, bound to `127.0.0.1` only (`network.interface: 127.0.0.1`).
  URL inside the container: `https://127.0.0.1:8444`. User: `agent`.
- Password: 24 random bytes from `openssl rand -base64 24`, written to
  `~/.vnc/stream-password` (mode 600) and piped into `kasmvncpasswd -u agent -ow`
  (owner + write rights), which stores the hash in `~/.kasmpasswd`. The password was never
  printed. To read it: `docker exec -u agent mothership cat /home/agent/.vnc/stream-password`.
  Both files are on the `mothership-home` volume.
- TLS: the agent user is not in the `ssl-cert` group, so it cannot read the image's
  snakeoil key. A self-signed cert was made with
  `openssl req -x509 -newkey rsa:2048 -nodes -days 365 -subj /CN=localhost` into
  `~/.vnc/self.pem` and `~/.vnc/self.key`.
- Config `~/.vnc/kasmvnc.yaml`:

  ```yaml
  network:
    protocol: http
    interface: 127.0.0.1
    websocket_port: 8444
    use_ipv4: true
    use_ipv6: false
    ssl:
      pem_certificate: /home/agent/.vnc/self.pem
      pem_key: /home/agent/.vnc/self.key
      require_ssl: true
    udp:
      public_ip: 127.0.0.1
  ```

- `~/.vnc/xstartup` runs `openbox-session` (with `XDG_RUNTIME_DIR` set);
  `~/.vnc/.de-was-selected` skips KasmVNC's desktop picker.
- Start: `vncserver :1 -select-de manual`. Stop: `vncserver -kill :1`.

Viewing from the host browser still needs the port published on the host's loopback
(`-p 127.0.0.1:8444:8444` in `scripts/run-sandbox.sh`) and `ALLOW_INPUT_TCP_PORTS=8444`.
Not changed here; `scripts/` is the owner's.

### Hosts the Editor tried

From `~/.config/unity3d/Unity/Unity.Licensing.Client.log` and `editor.log`:

| host | what | result |
|---|---|---|
| `license.unity3d.com` | licence requests | reached (allowlisted) |
| `public-cdn.cloud.unity3d.com` | config | reached (allowlisted) |
| `cdp.cloud.unity3d.com:443` | licensing analytics (`BigQueryExporter`) | **BLOCKED** (`Connection refused`, twice) |

That is the full list so far: the Editor has not gone past the terms. Sign-in will open
the Unity ID login and is likely to need more hosts. These were probed with
`scripts/denied-hosts.sh` and are blocked, **but the Editor has not tried them yet**:
`unity.com`, `unity3d.com`, `login.unity.com`, `core.cloud.unity3d.com`,
`config.uca.cloud.unity3d.com`, `perf-events.cloud.unity3d.com`. Rerun the hostname check
after sign-in rather than adding them in advance.

### Licence steps (for a person)

1. Read the password: `docker exec -u agent mothership cat /home/agent/.vnc/stream-password`.
2. Open the desktop. From inside the container network it is `https://127.0.0.1:8444`
   (user `agent`). From the host browser, the port must be published first (see above).
   The browser warns about the self-signed cert.
3. The Editor is already waiting (PID in `pgrep -x Unity`). If it is gone, start it in an
   xterm on the desktop:
   `/opt/unity/editors/6000.3.10f1/Editor/Unity -force-vulkan -createProject /workspace/sandbox/EmptyProject -logFile /workspace/sandbox/editor.log`
4. In "Unity Editor Software Terms", read the terms, tick
   "I have read and agree to the Unity Editor Software Terms", click **Accept and Continue**.
5. Sign in with the Unity ID when asked and choose the Personal licence (or the team's
   seat). If the login page or activation hangs, the firewall is blocking a host: collect
   them with
   `grep -oE '[a-z0-9.-]+\.(com|net|io)(:[0-9]+)?' ~/.config/unity3d/Unity/Unity.Licensing.Client.log | sort -u`
   and `scripts/denied-hosts.sh <host>`, then extend `allowlist.txt`.
6. The licence lands in `~/.local/share/unity3d/Unity/` (on the `mothership-home` volume).
7. Then hand back for the rest of step 4: the project opens, and the agent takes the
   screenshot and greps `editor.log` for the device line (`Vulkan API version`, `Renderer:`).

### Findings and risks

- **`vulkaninfo` (full mode) fails on the KasmVNC display** with
  `X Error ... BadMatch (X_CreateWindow)` during its surface probe. It is not a blocker:
  `vkcube` creates a Vulkan swapchain on the same display and renders on the RTX 4070.
  `--summary` (no surface probe) works.
- **Xvnc has no DRI3** (`xdpyinfo` lists `Present` and `GLX`, not `DRI3`). With
  `drinode /dev/dri/renderD128` it logs `libEGL warning: failed to open /dev/dri/card1:
  Permission denied` (card1 is `0660 nobody:nogroup`). Setting
  `GBM_BACKENDS_PATH=/lib/gbm` (where the NVIDIA GBM backend is) clears those warnings
  but does not add DRI3. Vulkan works without it (re-tested with and without the variable),
  so it is not needed. The likely cost is how frames reach the VNC framebuffer
  (a CPU copy), which may matter for frame rate in large scenes. Not measured.
- KasmVNC logs `ffmpeg: Could not open libavformat.so` and
  `Hardware video encoding acceleration capability: unavailable`: the stream is
  CPU-encoded. Fine for Editor work; add `libavformat60` (Ubuntu 24.04) to the image if
  smoother video is wanted.
- openbox logs `openbox-xdg-autostart requires PyXDG`; harmless (`python3-xdg` silences it).
- The container's PID 1 is `sleep infinity`, which does not reap orphans. Killed GUI
  processes stay as zombies. Harmless at this scale; `docker run --init` fixes it
  (a change to `scripts/run-sandbox.sh`).
- KasmVNC's screenshot API (`/api/get_screenshot`) returned a black frame with no viewer
  connected. Screenshots here were taken from the X framebuffer with a small Xlib script
  (no extra packages). Adding `x11-apps` (`xwd`) or `imagemagick` to the image would
  make this simpler.

### Commands that worked (run 2)

```bash
export XDG_RUNTIME_DIR=/tmp/claude-1000/xdg; mkdir -p -m 700 "$XDG_RUNTIME_DIR"
vulkaninfo --summary | sed -n '/^Devices:/,$p'
ldd /opt/unity/editors/6000.3.10f1/Editor/Unity | grep 'not found'

# KasmVNC (files described above)
umask 077; mkdir -p ~/.vnc
openssl rand -base64 24 | tr -d '\n' > ~/.vnc/stream-password
p=$(cat ~/.vnc/stream-password); printf '%s\n%s\n' "$p" "$p" | kasmvncpasswd -u agent -ow ~/.kasmpasswd >/dev/null; unset p
openssl req -x509 -newkey rsa:2048 -nodes -days 365 -subj /CN=localhost \
  -keyout ~/.vnc/self.key -out ~/.vnc/self.pem
touch ~/.vnc/.de-was-selected
vncserver :1 -select-de manual
awk 'NR>1 && $4=="0A"{print $2}' /proc/net/tcp     # 0100007F:20FC = 127.0.0.1:8444
curl -sk -o /dev/null -w '%{http_code}\n' https://127.0.0.1:8444/   # 401

# Vulkan on the desktop
DISPLAY=:1 vkcube

# Editor
DISPLAY=:1 setsid /opt/unity/editors/6000.3.10f1/Editor/Unity -force-vulkan \
  -createProject /workspace/sandbox/EmptyProject -logFile /workspace/sandbox/editor.log &
```

### Recommendation

**Go**, pending the licence step. Vulkan on the RTX 4070 works in the container and
renders onto the loopback-only, password-protected KasmVNC desktop, and the Editor runs
there. Next: a person accepts the terms and signs in (steps above). The agent then
finishes step 4 and records the `editor.log` device line, which confirms the Editor itself
chose Vulkan on the RTX 4070 rather than a fallback. Watch frame rate in the Editor once it
is open, because of the missing DRI3. Fallback, if the Editor will not use the GPU through
Xvnc: run the Editor on the host and use the container for code and headless
(`-batchmode -nographics`) builds.

Proposed changes, all optional, none applied:
- `scripts/run-sandbox.sh`: `-p 127.0.0.1:8444:8444`, `ALLOW_INPUT_TCP_PORTS=8444`, `--init`.
- `.devcontainer/Containerfile`: `libavformat60`, `python3-xdg`, `x11-apps`.
- `allowlist.txt`: `cdp.cloud.unity3d.com` only if the Unity analytics errors bother you
  (licensing went on without it). Add the sign-in hosts once the Editor has tried them.

## Run 1 (2026-11-30, original image)

**Outcome: blocked at step 1.** The GPU was passed through, but the image had no Vulkan
loader, no X server, no desktop and no Editor runtime libraries. Installing them needed
root (`apt-get`), and the Ubuntu mirrors were blocked. Fixed by the image rebuild for run 2.

| item | result | evidence |
|---|---|---|
| GPU visible | PASS | `nvidia-smi`: `NVIDIA GeForce RTX 4070`, driver 620.73.04, 12282 MiB. `/dev/nvidia*`, `/dev/dri/card1`, `/dev/dri/renderD128` present. |
| NVIDIA Vulkan ICD | PASS | `/etc/vulkan/icd.d/nvidia_icd.json` → `libGLX_nvidia.so.0`, `api_version 1.4.357`. |
| `vulkaninfo` | NOT TESTED | No loader (`libvulkan.so.1`) and no `vulkaninfo`; `apt-get` needs root, `archive.ubuntu.com` blocked, no compiler. |
| Unity Hub | NO | `hub-dist.unity3d.com` blocked. Not needed: the Editor installs without it. |
| Unity 6 LTS Editor | PASS | 6000.3.10f1 from the Hub release feed `https://public-cdn.cloud.unity3d.com/hub/prod/releases-linux.json`, downloaded from `download.unity3d.com`, `md5sum -c` OK, unpacked to `/opt/unity/editors/6000.3.10f1` (8.1 GB). Tarball in `/opt/unity/downloads` (4.4 GB, can be deleted). |
| Editor start | NO | `error while loading shared libraries: libGL.so.1`; 17 libraries missing (GTK 3, X11, GL, Pango, Cairo, GLib). |
| KasmVNC | NO | `Xkasmvnc` missing 10 libraries plus Perl/X packages from the Ubuntu archive. |

Blocked hosts found in run 1: `archive.ubuntu.com`, `security.ubuntu.com`,
`hub-dist.unity3d.com`, `services.api.unity.com`, `sdk.lunarg.com`. Allowlisted but failing
the probe (stale addresses, try `firewall-refresh`): `codeload.github.com`, `api.nuget.org`.

Editor install commands:

```bash
curl -sS -o rel.json https://public-cdn.cloud.unity3d.com/hub/prod/releases-linux.json
mkdir -p /opt/unity/downloads && cd /opt/unity/downloads
curl -fsS --retry 3 -C - -o Unity-6000.3.10f1.tar.xz \
  https://download.unity3d.com/download_unity/e35f0c77bd8e/LinuxEditorInstaller/Unity.tar.xz
echo "d575da705f9f8d9d6bc4bf70546eca04  Unity-6000.3.10f1.tar.xz" | md5sum -c -
mkdir -p /opt/unity/editors/6000.3.10f1
tar -xJf Unity-6000.3.10f1.tar.xz -C /opt/unity/editors/6000.3.10f1
```

Nothing in run 1 needed root beyond `apt-get install`, which the image rebuild covered.
