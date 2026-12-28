# F1 India

An F1 arcade/meme racing game set across **Hyderabad City**, **NH-65 Expressway**, and the **Woxsen University Campus**, built with **Unity 6 (URP)** targeting **WebGL2**, with **Blender** Python-generated 3D assets and automated **GitHub Actions → Vercel** deployment.

## Key Features

- **Connected Open World:** Race between Hyderabad's Financial District, Grand Roundabout, and HITEC City, blast down the NH-65 Expressway, and explore the mapped-out Woxsen University Campus with seamless sector streaming.
- **Indian Traffic & Hazards:** Dynamic buses, scooters, trucks, and other crashable traffic vehicles with collision physics, VFX, audio, destructible props, speed breakers, boost gates, crowd & heat systems, and in-world challenges.
- **Custom Shaders & Atmosphere:** URP shaders for procedural cloud sky, volumetric fog & smoke, PBR roads, terrain detail, planar water caustics, headlight beams, cutout foliage, Fresnel/subsurface lighting, and a cycleable weather/time-of-day controller.
- **Audio & HUD:** Synthesized F1 engine audio, world audio, live telemetry HUD, minimap, and pause menu with quality presets.
- **WebGL2 Deployment:** One-click WebGL release optimization (`Tools > F1 Hyderabad > Apply WebGL Release Settings`) with Brotli compression and automated CI/CD builds deployed to Vercel via GitHub Actions.

## Controls

| Key | Action |
| --- | --- |
| `W` / `A` / `S` / `D` or Arrow Keys | Drive / Steer / Brake / Reverse |
| `Space` | Handbrake / Drift |
| `Shift` | DRS / Boost |
| `H` | Horn |
| `L` | Toggle Headlights |
| `C` | Cycle Camera |
| `R` | Reset Car on Track |
| `T` | Cycle Weather / Time-of-Day Preset |
| `K` | Toggle Dynamic Weather Cycle |
| `Esc` / `M` | Pause Menu |
| `1` | Warp to Hyderabad · Financial District |
| `2` | Warp to Hyderabad · Grand Roundabout |
| `3` | Warp to Hyderabad · HITEC City |
| `4` | Warp to NH-65 Expressway |
| `5` | Warp to Woxsen University Campus |

## Project Structure

```text
f1_india/
├── .github/workflows/
│   └── deploy-vercel.yml      # GitHub Actions WebGL build & Vercel deploy
├── blender/                   # Source .blend files & generator scripts (outside Unity Assets/)
│   ├── campus/                # Woxsen campus kit, upgrades & realistic foliage scripts/.blend
│   ├── cars/                  # F1 car generator script & .blend
│   ├── hyderabad/             # Hyderabad towers, props & Indian city texture generators
│   ├── fetch_and_build_textures.py
│   └── fetch_and_build_building_textures.py
├── F1IndiaUnity/              # Unity 6 (6000.7.1f1) URP project (WebGL target)
│   ├── AgentScripts/          # Editor automation scripts (campus build, car setup, verification)
│   └── Assets/
│       ├── Editor/
│       │   └── WebOptimizer.cs
│       └── _Project/
│           ├── Art/           # Models, Materials, Textures, GeneratedMeshes/Textures
│           ├── Editor/        # WoxsenBoxUvPostprocessor.cs
│           ├── Prefabs/       # F1 car & Hyderabad prefabs
│           ├── Scenes/        # WoxsenCampus.unity
│           ├── Scripts/
│           │   ├── Core/      # WoxsenPalette
│           │   ├── Hazards/   # Traffic, crashable vehicles, destructible props, crowd, heat
│           │   ├── Rendering/ # Atmosphere, quality manager, planar reflection, flag flutter
│           │   ├── Track/     # City generator, boost gates, challenges, sector streaming
│           │   ├── UI/        # Telemetry HUD, minimap HUD, pause menu
│           │   └── Vehicle/   # Car controller, camera rig, audio synth, VFX, world audio
│           ├── Settings/      # Volume profile, physics material, sun flare
│           └── Shaders/       # Custom URP shaders (sky, fog, smoke, road PBR, water, foliage)
├── vercel.json                # Brotli/gzip Content-Encoding & MIME headers for WebGL assets
├── LICENSE                    # CC BY-NC-ND 4.0 license & copyright notice
└── README.md
```

## Blender → Unity Asset Workflow

1. Keep source `.blend` files and Python generator scripts inside `blender/` (outside `F1IndiaUnity/Assets/` to avoid unwanted auto-imports).
2. Use **Metric** units in Blender (`1m = 1 Unity unit`) and apply scale/rotation (`Ctrl+A`) before exporting.
3. Export finished meshes as `.fbx` or `.glb` into `F1IndiaUnity/Assets/_Project/Art/Models/`.

## Development & WebGL Deployment

### Local Unity Project

- **Unity Version:** `6000.7.1f1` (URP, WebGL build target).
- Open `F1IndiaUnity/` in Unity Hub and load `Assets/_Project/Scenes/WoxsenCampus.unity`.
- Before building for WebGL manually, run **Tools → F1 Hyderabad → Apply WebGL Release Settings** ([`WebOptimizer`](F1IndiaUnity/Assets/Editor/WebOptimizer.cs)) to enable Brotli compression, code stripping, and explicit-only exceptions.

### Automated CI/CD (GitHub Actions → Vercel)

Pushes to `main` (or manual `workflow_dispatch` runs) trigger [`.github/workflows/deploy-vercel.yml`](.github/workflows/deploy-vercel.yml), which:

1. Caches `F1IndiaUnity/Library` and builds the WebGL player using `game-ci/unity-builder@v4`.
2. Copies [`vercel.json`](vercel.json) into `builds/WebGL/F1India/` to configure `Content-Encoding` (`br`/`gz`) and MIME headers for `.wasm`, `.js`, and `.data` files.
3. Deploys the build to production on Vercel.

Required repository secrets: `UNITY_LICENSE`, `UNITY_EMAIL`, `UNITY_PASSWORD`, `VERCEL_ORG_ID`, `VERCEL_PROJECT_ID`, and `VERCEL_TOKEN`.

## License

Copyright (c) 2026 **Shaik Imaduddin ([Imad-81](https://github.com/Imad-81))**. All rights reserved except as expressly granted below.

This project (code, assets, models, shaders, and documentation) is licensed under the **[Creative Commons Attribution-NonCommercial-NoDerivatives 4.0 International (CC BY-NC-ND 4.0)](https://creativecommons.org/licenses/by-nc-nd/4.0/)** license. See [LICENSE](LICENSE) for the full terms.

- **You may** view, play, and share the unmodified project with proper attribution to Shaik Imaduddin (`Imad-81`).
- **You may not** use it for commercial purposes or distribute modified/derivative versions without prior written permission from the copyright holder.

