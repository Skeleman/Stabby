# world-storage step 4 (b/storage-4)

- Node grids (NodeGrid.cs): zone biome+variant, climate T/P and Unity look colours at 45 m (stride 4 at 2048, 1 at 512 so 512 output is unchanged). Fine-cell indexers kept; floats bilinear, discrete nearest. Zone nodes take the nearest non-water biome in their footprint so land never reads "no biome".
- Chunk format 8, WorldFile.Version 11, GeneratorVersion 367. WorldChecks.CheckNodeGrids added. No seed pins changed.
- Unity: TerrainLookData Colors on nodes (M, Stride), GroundColor warp in node units.
- Not moved: strata Offsets and Beach stay per cell (shared with Detail/NearField/GroundBake); follow-up.
- TwentySeedsPassEveryCheck (Sweep) fails identically on main (seeds 104, 115 collision vs mesh height); the 2048 seed 3 collision violation also exists on main.

## 2048 seed 3 (main dll vs branch)
| | main | branch |
|---|---|---|
| map file | 55.14 MB | 55.01 MB |
| generate | 9.8 s | 10.1 s |
| mound+ground | 15.3 s | 14.6 s |
| decode read | 131 ms | 113 ms |

Disk saving is small: the old climate was already coarse and biome planes compressed well.

## Shots
out/shots/borders-sheet.png (main left, branch right, same pose 7301.3,11047.5,144.8; STABBY_BORDER_AT). Differences are subtle: coat boundaries are 45 m blockier-but-warped, no visible regressions.
