# Miasma models (risks S1 and S2)

Three throwaway prototypes of the miasma simulation on the real Milestone 1 terrain (`src/MiasmaGame.World`),
compared for behaviour, stability, conservation, determinism and cost. Findings: [REPORT.md](REPORT.md).

Pure C# (.NET 10), no Godot. Nothing here is used by the game.

## Run

From the repository root (PowerShell or Git Bash):

```
dotnet run -c Release --project experiments/miasma-models -- all          # everything, ~3 min
dotnet run -c Release --project experiments/miasma-models -- scenarios    # behaviour + raw frames
dotnet run -c Release --project experiments/miasma-models -- stability    # time-step sweep
dotnet run -c Release --project experiments/miasma-models -- determinism  # bit-identical runs, Read, 1 h drift
dotnet run -c Release --project experiments/miasma-models -- bench        # ms per step at 128², 256², 512²
python -I experiments/miasma-models/sheets.py                             # raw PPM frames -> images/*.png
```

Always `-c Release` for timings. Each command writes `results-<command>.txt` next to this file.

## Layout

| Path | What |
|---|---|
| `src/Grid.cs` | Static fields from `WorldData`: terrain height per cell, forest density, mobility (porosity), determination. 256² and 512² mirror-tile the 128 m forest |
| `src/Model.cs` | Shared state (density = thickness of the layer in metres), parameters, growth rule, player forces (Push, Cut, Whirl, Spin) written into a fading wind field |
| `src/FluxModels.cs` | A: virtual pipes (flux with momentum). B: Darcy / flux-form advection (no momentum). Same four-pass conservative scheme |
| `src/AutomatonModel.cs` | C: rule-based cellular automaton, in-place sweeps |
| `src/Image.cs` | Top-down PPM frames |
| `src/Program.cs` | Scenarios, measurements, benchmarks |
| `sheets.py` | Tiles frames into contact sheets (rows = models, columns = time) |
| `images/*.png` | Contact sheets; `images/raw/` holds the frames (ignored by git) |
