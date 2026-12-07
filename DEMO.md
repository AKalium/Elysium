# Web demo

The demo combines the time and daily economy feature with the latest main assets and UI.
It starts at the main menu, continues through Dawny's intro, then opens MainScene.

## Build

Use Unity 6000.6.2f1 with Web Build Support installed. Run `git lfs pull` after
cloning or pulling to download the actual font and image files.

Choose **Elysium > Build Web Demo**. This uses the **Web - Desktop - Development**
profile and writes to `Builds/WebGL-Demo`. The build command checks the three
enabled scenes, missing scripts, placeable graphics, shop mappings, and clock/economy components.

## Run locally

Run `./Start-WebDemo.ps1` from PowerShell in the project folder, then open
http://localhost:8080. Keep that PowerShell window open during the demo; Ctrl+C
stops the server. Use `-Port 8081` if port 8080 is occupied.

The script uses Python bundled with Unity Web Build Support, so no separate
Python installation is required. Alternatively, serve the entire
`Builds/WebGL-Demo` folder using a local web server. Opening index.html directly
from File Explorer will not work reliably with WebGL.

## Automatic publishing

The workflow runs on pushes to main in AKalium/Elysium. It also accepts a
manual run from Actions on main. It builds the exact commit, checks the
WebGL files referenced by index.html, and uploads the web-demo artifact.
The publish job skips outdated revisions and writes only to the dedicated
gh-pages branch of kelsxcx/elysium_sprint3_demo. Keep that branch for
generated output. The demo repository's main branch retains the previous build.

One-time setup

1. In the source repository, add GameCI Actions secrets UNITY_LICENSE,
   UNITY_EMAIL, and UNITY_PASSWORD. See https://game.ci/docs/github/activation/.
2. Generate a dedicated SSH key pair. Add the public key as a write-enabled
   deploy key on kelsxcx/elysium_sprint3_demo. Add the private key as the
   DEMO_DEPLOY_KEY Actions secret on AKalium/Elysium.
3. Merge the workflow into main. Check Actions for a successful build and
   publish. If setup finishes later, rerun the workflow on main.
4. In the demo repository, set Settings → Pages → Deploy from a branch to
   gh-pages and / (root). Check https://kelsxcx.github.io/elysium_sprint3_demo/
   by starting a new game. To roll back, reselect the previous Pages source.

The WebGL profile should use disabled compression or decompression fallback.
The standalone TimeEconomyVerification scenario assumes historical balance
values and is separate from the deployment checks.
