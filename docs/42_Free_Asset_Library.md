# 42 — Free asset library

A library of free third-party assets, picked from the [Free-Game-Dev-Assets](https://github.com/TMHSDigital/Free-Game-Dev-Assets)
catalog (2026-12-03). The catalog itself holds no files, only ~490 links; this is the part that fits HADAL (deep-sea, sci-fi,
mobile 4X) and may be used commercially.

## Where it lives

- On disk at `ExternalAssets/` in the repo root. That folder is **git-ignored** and sits **outside `Assets/`**, so Unity does not
  import it and nothing reaches the APK by accident. The raw downloads stay in `ExternalAssets/_zips/` to re-extract.
- To use a piece: copy only that file into the right `Assets/_Hadal/...` folder, then add a line to the **Shipped** table below.
  Sounds go through `Resources/Audio/Sfx/<snake_case>.ogg` (GameAudio); models through `Art/...` like the existing creatures.
- The library is local to this PC. Rebuild it from the sources below if it is lost (every link is a plain public download).

## What is in it

| Folder | Pack | Author | Licence | Contents | Where it can help HADAL |
|---|---|---|---|---|---|
| `audio/kenney-sci-fi-sounds` | Sci-Fi Sounds | Kenney | CC0 | 70 OGG: engines, force fields, lasers, metal impacts, doors, computer noise | Sub engines, shields, siege waves, reactor and door sounds |
| `audio/kenney-interface-sounds` | Interface Sounds | Kenney | CC0 | 100 OGG clicks, toggles, confirmations, errors | More UI variety (tabs, scroll, confirm, deny) |
| `audio/kenney-music-jingles` | Music Jingles | Kenney | CC0 | 85 short jingles | Reward, level-up, event start/end stings |
| `vfx/kenney-particle-pack` | Particle Pack | Kenney | CC0 | 80 particle sprites (sparks, glows, smoke, magic) | Bubbles, sonar, hits, build/upgrade bursts |
| `vfx/kenney-smoke-particles` | Smoke Particles | Kenney | CC0 | Smoke and explosion sprite sets | Vent plumes, explosions, silt clouds |
| `3d/kenney-modular-space-kit` | Modular Space Kit | Kenney | CC0 | Corridors, rooms, hatches (FBX/OBJ/GLB) | Base interior, station corridors |
| `3d/kenney-space-kit` | Space Kit | Kenney | CC0 | Structures, domes, pipes, rovers, rocks | Outpost props, hub decoration, world props |
| `3d/quaternius-animated-fish` | Animated Fish Pack | Quaternius | CC0 | Fish ×3, shark, manta ray, dolphin, whale (animated FBX) | **Ambient sea life** on the world map and around bases |
| `3d/quaternius-animated-monsters` | Animated Monster Pack | Quaternius | CC0 | Bat, dragon, skeleton, slime (animated) | Placeholders only; little fits the sea |
| `3d/quaternius-animated-mech` | Animated Mech Pack | Quaternius | CC0 | Animated mechs | Diving suits / walker units |
| `3d/quaternius-modular-scifi-megakit` | Modular Sci-Fi MegaKit (Standard) | Quaternius | CC0 | Walls, floors, doors, props for sci-fi interiors | Base interior, research lab, hangar |
| `3d/quaternius-scifi-essentials` | Sci-Fi Essentials Kit | Quaternius | CC0 | Sci-fi enemies, guns, props (+ textures) | Drones, turrets, props |
| `3d/quaternius-ultimate-space-kit` | Ultimate Space Kit (GLB re-upload by wipgio) | Quaternius | CC0 | Bases, vehicles, astronauts, planets | Outposts, vehicles |
| `textures/ambientcg/*` | Ground054/080/111, Rock064, Metal027/029/063/064, MetalPlates006/013 | ambientCG | CC0 | 1K PBR sets (colour, normal, roughness, AO, …) | Seabed sand/rock, hull and plate metal |
| `ui/kenney-ui-pack` | UI Pack | Kenney | CC0 | Buttons, panels, sliders, icons | Reference and filler; our UI kit stays primary |
| `ui/game-icons` | game-icons.net (SVG, white) | Lorc, Delapouite and others | **CC BY 3.0** | ~4,100 SVG icons | Item, research, buff and event icons — **needs credit** |
| `fonts/orbitron` | Orbitron (variable) | The League of Moveable Type | **OFL 1.1** | 1 TTF + licence | Numbers and English-only labels. **Lacks ğ, ş, İ, Cyrillic and CJK**, so never for localised text (fallback would mix fonts) |

Sources: Kenney and Quaternius packs from their own OpenGameArt uploads (opengameart.org/users/kenney, /users/quaternius);
ambientCG from ambientcg.com; game-icons from game-icons.net; Orbitron from google/fonts. Each folder keeps its own licence file.

## Licence rules

- **CC0** (everything except the two below): free for commercial use, no credit required. We still list the packs in the
  in-game credits as a courtesy.
- **game-icons.net, CC BY 3.0**: commercial use allowed, **credit is required** — the credits screen must name game-icons.net
  and the artists of the icons we ship. Only copy icons we actually use.
- **Orbitron, OFL 1.1**: may be embedded and shipped; the font may not be sold on its own and a modified version may not be
  called "Orbitron". Ship `OFL.txt` with it.
- Skipped for now: Quaternius Ultimate Spaceships (opengameart.org/content/lowpoly-spaceships-pack, 103 MB, the mirror was too
  slow and the pack is far from HADAL's look).
- Not taken on purpose: anything marked `needs-review`, `per-item`, AI-generated samplers, packs whose licence forbids
  commercial use, and engine-specific samples (Unreal, Godot).

## Shipped

Assets copied from the library into `Assets/` (keep this list in step with the credits screen):

| Asset | From | Used for |
|---|---|---|
| — | — | — |
