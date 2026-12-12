# CreatureManager effect recordings

The default sound bank contains **87 mono WAVs at 48 kHz, 16 bit** in 24 folders. Each sound has three to five takes. The game chooses a different take from the previous playback of that layer on the same client. These files are production inputs. Players need only the bundled plugin.

## Source recordings

These three OpenGameArt packs are offered under CC0. The filenames below are the inputs to `BakeFoley.py`. The production WAVs combine edited recordings with synthesized resonances, motion and room responses. No Valheim clips or raw source archives are included in the new bank.

| Author and pack | Archive |
| --- | --- |
| [OwlishMedia · Sound Effects Pack](https://opengameart.org/content/sound-effects-pack) | `Owlish Media Sound Effects.zip` |
| [rubberduck · 100 CC0 SFX](https://opengameart.org/content/100-cc0-sfx) | `100-CC0-SFX_0.zip` |
| [rubberduck · 75 CC0 breaking / falling / hit SFX](https://opengameart.org/content/75-cc0-breaking-falling-hit-sfx) | `sfx_breaking_and_falling.zip` |

## Making changes

Normal builds embed the existing `assets/cm_modifier_fx`. To rebuild from the WAVs, run the following from the repository root in PowerShell.

```powershell
& ./tools/ModifierFX/Build.ps1
dotnet build CreatureManager.sln -c Debug -p:DeployToGame=true
```

To edit the sound design, place the three archives together, edit the cue definitions and render to a fresh folder. The reference render used Python 3.12, NumPy 2.3.5 and FFmpeg 9.0.2. The random seed is fixed. Decoder versions can affect the resulting samples.

```powershell
python ./tools/ModifierFX/BakeFoley.py 'D:\Recordings' 'D:\NewTakes' --ffmpeg ffmpeg
```

Review the takes before replacing the corresponding folders under `tools/ModifierFX/Foley`. For a new sound, update `ModifierSound.cs` and the relevant cue in `CreatureModifierAudio.cs`. The default Unity build checks every named bank. Passing `-AudioDirectory` allows partial banks for development and **replaces the project bundle**. Rebuild with the default inputs when finished.

## Listening checks

- Reflection opens with a sharp iron impact. Listen for the plate ringing over a quieter, low metal resonance. Deathward starts with a fracture and brings up the healing tone later. Soulbound uses a separate strained snap.
- Vortex should keep a short contact and a heavy body. Blink uses two layers only at the origin. The destination remains silent.
- NecromancerCast and VoidLoop use four-second PCM loops. Check a long cast, a cancellation and a successful transition. VoidConnect and VoidArrival have different cues.
- Compare tone at matched loudness. Then turn off per-scene normalization and compare against the previous game clips at the same listener position and mixer settings. Check distance attenuation, repeated impacts and the combined peak.
- The per-effect trim in `CreatureModifierAudio.PlayLayers` applies only to bundled recordings. All layers of the same effect share the trim. Keep this gain out of the WAVs and the game fallback. Loops retain their volume envelopes, and boosted one-shots use the playback scale to avoid the source volume cap.
