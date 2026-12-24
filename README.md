# F1 India Meme Game

A low-poly F1 meme racing game set on Indian roads and a mapped-out university campus, built with **Unity 6 (URP)** targeting **WebGL**, with **Blender** for low-poly assets.

## Folder Structure

```text
f1_game/
├── F1IndiaUnity/              # Unity 6 (6000.7.1f1) URP project (WebGL target)
│   └── Assets/_Project/
│       ├── Art/
│       │   ├── Models/        # Exported .fbx / .glb assets from Blender
│       │   ├── Materials/
│       │   └── Textures/
│       ├── Audio/
│       ├── Prefabs/
│       ├── Scenes/
│       ├── Scripts/
│       │   ├── Core/
│       │   ├── Hazards/
│       │   ├── Track/
│       │   ├── UI/
│       │   └── Vehicle/
│       └── Settings/
├── blender/                   # Source .blend files (kept outside Unity Assets/)
│   ├── cars/
│   ├── props/
│   └── campus/
└── builds/
    └── webgl/                 # WebGL build output
```

## Blender → Unity Asset Workflow

1. Keep source `.blend` files inside `blender/cars`, `blender/props`, or `blender/campus` (outside `F1IndiaUnity/Assets/` to avoid flaky auto-imports).
2. Use **Metric** units in Blender where `1m = 1 Unity unit`, and apply scale/rotation (`Ctrl+A`) before exporting.
3. Export finished low-poly meshes as **`.fbx`** or **`.glb`** into `F1IndiaUnity/Assets/_Project/Art/Models/`.

## Unity CLI & MCP Commands

Unity CLI (`~/.unity/bin/unity`) and the `com.unity.pipeline` package are configured so you (and Antigravity via Unity MCP) can inspect and drive the running Editor:

```bash
# Open the project targeting WebGL and wait until the Editor is ready
unity open /Users/imadmac/projects/f1_game/F1IndiaUnity --build-target WebGL --until-ready

# Check live Editor status
unity status

# List available Editor commands exposed by Pipeline
unity command --project-path /Users/imadmac/projects/f1_game/F1IndiaUnity
```

## Notes

- **Target platform:** WebGL (keep draw calls, textures, and poly counts lean for smooth browser performance).
- **MCP config:** Unity MCP is configured in `~/.gemini/config/mcp_config.json` alongside `blender-mcp` and `forma`.
