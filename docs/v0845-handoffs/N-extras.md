# N-extras handoff (worker, branch n-extras from update-next)

Assignment: user item 17 (chat-sent sound) and item 14 (roguelike stats page). Worktree only; commit to n-extras; never push or merge.
Rules read: root CLAUDE.md (sounds are our own code: Tape, SoundBook, Mixer; new enum values only at the END; Gl2D mirrors every App page; no RID or Version in Core/Content/Play).
Line endings: repo is `* -text` with mixed endings per file. Edit tool keeps each file's own; `git diff --stat` checked before each commit.

## Task A: chat sent chime (item 17)
- `Sfx.ChatSent` at the END of the enum (`Play/Sound/SoundBook.cs`), recipe in `SoundBookRest.cs` Other(): two soft bell notes (keys 84 then 89, a fourth up, 70 ms apart), `Done(0.12, 0.07)`.
- Played in `ChatView.Send()` of both games only when `Lobby.CleanChat` gives a line (so Enter and the Send button, which both call Send; empty or spaces-only text and a view with no lobby play nothing).
- Send button vs the global click: the WPF game plays `Sfx.Click` for EVERY `ButtonBase` through one class handler (`Sounds.TurnOn`, `Sound/Sounds.cs`); there is no per-button exemption, so in the WPF game the Send button plays the click AND the chime (left as is, as told). The Gl2D buttons play no click of their own, so there only the chime plays.
- Tests: `SoundTests.The_chat_chime_...`, `ModesPageTests.Chat_Send_chimes_only_when_a_line_is_really_sent` (App), `LaneOOnlineTests.Sending_a_line_chimes_from_Enter_and_from_the_Send_button_but_an_empty_line_does_not` (Gl2D).

## Task B: roguelike stats (item 14)
- `Play/Players/RunRecord.cs`: `RunRecord` (WhenUtc, School, Arc, RowsDone, NodesDone, Level, Gold, Cleared, FromLater bucket, `RunRecord.Of(run, cleared, whenUtc)`), `SchoolRuns`, pure `RunHistoryStats.Of(runs)` (Runs, Cleared, BestFloor, BestLevel, Schools most played first then by name).
- A run is ONE floor (`Run.Arc`), so "start floor" and "floor reached" are the same number: `Arc`. `RowsDone` is the furthest map row with a finished node (boss = 16).
- `Player.Runs` (default empty; old files and `"runs": null` load with none), `PlayerStore.Add(Player, RunRecord, out saved)` through `Change`.
- Appended where a solo run ends: App `MainWindow.Run.cs` `EndRun` (won or lost) and `AbandonRun` (backpack End Run, only once the save was deleted); Gl2D `AppRouter.Run.cs` twins. The online run path (`OnMultiOver`/`MultiRunEnded`, `LeaveMultiRun`) never calls these.
- "Roguelike" panel on the Stats page, last panel, both games (`StatsPage.RoguelikePanel`), always shown (also for a player with no duels); "No runs yet." when empty; text only through `PageParts.Text/Panel`.

## Verification commands (all from the worktree root, Bash, foreground)
See the final report in the chat; numbers recorded there.

## Banked questions
- A run covers one floor, so "floor reached" equals the floor played; a "furthest row" is recorded instead. Say if the panel should show something else (for example average rows).
- Online (co-op, competitive) runs write no record; say if they should get their own panel later.
