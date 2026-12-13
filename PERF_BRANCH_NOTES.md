# Branch perf-offthread (2026-12-14): main-thread work moved off
BUILT ONLY in this worktree, not installed, untested. Rebased on main 10d9cc0 (1.2.22). Batched drops are resolved under their calibre scope (CalMods.Enter/Done in Spray.Late and its fallback). No version bump yet.

Log basis (1.1.19-1.1.21 raids): mod avg 0.7-1.7 ms/frame, spikes 5-14 ms; wound hole writes up to 6.9 ms main thread (first write, not kept), 1.4-2.8 kept; spray+landings up to 3.9 ms; one limb cut 80 ms (piece 75, 1 skin: likely a GC).

1. Wound hole writes (GoreMesh, shared file): a kept mesh's channels go with the background job (Begin takes them out of the cache); new vertices, uvs, bone weights and blend shapes are blended ON THE THREAD (Blend); End only uploads (Upload). Write = Blend + Upload, same result. BlendInto's mix list is [ThreadStatic]. Log: "background ... blend X".
2. Read ahead (Cutter.TickPrepare): a mesh copied ahead gets its channels read one prep step later (GoreMesh.Preload; cache keeps 8 of 32 free), so the first hole is a "kept" write. Setting "Read body meshes ahead" (on). Log "[Gore] read X ahead: N ms" when >= 3 ms.
3. Drop flights (Spray): every step of every flight due this frame goes into one RaycastCommand batch (sent at the end of Spray.Tick, read in Plugin.LateUpdate -> Spray.Late, same frame). First hit lands; an own-body hit (Ign) continues step by step from there. While a batch is out, new flights trace one by one. Error -> batch off, old path. Setting "Spray: trace drops on worker threads" (on). Summary: "drops traced in batches N (B batches, R rays)".
4. Bodies.Drawn (summary log, every 5 s, outside the mod timer): renderer list kept per body, found again every 15 s.
5. Limb cut log: ", memory cleanup ran" when a GC happened inside the cut.

TEST: a raid with shooting/blasts; compare the 30 s "time by part" line (spray+landings, upload) and the "background skin cuts ... main thread avg/worst" lines with the 1.1.20 log; check landings look the same (floors/walls, exit sprays past the own body); toggle both new settings off to compare. Watch for "drop ray batch" warnings.
Not done (ideas): torso insides ahead (Torso.Prepare exists, costs an extra body per bot), gush ribbons on the GPU, limb piece mesh on a thread.
