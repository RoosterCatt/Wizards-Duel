# N-bazaar phase handoff (supervisor, Opus 4.8 / medium)

Worktree: `D:\My projects\Coding\ClaudeCode\Projects\W101 PVP\.claude\worktrees\n-bazaar`
Branch: `n-bazaar` (from update-next a53bd3f). Commit here only; never push/merge.
Supervisor calibration: Opus 4.8, medium (set 2026-12-01).

## Hard rules (binding, from project CLAUDE.md + brief)
- Determinism: all dice via IRandom; never reorder rolls; no clock/hash-order.
- Gl2D mirrors every App page. App = WPF (src\ArcanaDuel.App), Gl2D = OpenGL (src\ArcanaDuel.Gl2D). Play holds the logic both use.
- No balance/number changes. No RID/Version in Core/Content/Play (breaks cross-play stamp).
- Sketch.Ask instead of MessageBox.
- Repo is `* -text`, MIXED line endings per file: keep each file's own. Never Python text-mode writes. Before each commit run `git diff --stat` and treat a whole-file rewrite as a bug.
- Verify: build only changed projects; run only touched test classes with --filter; Coordinator runs full suites after merge. Before hand-up: `dotnet build ArcanaDuel.slnx -c Debug`, 0 warnings.

## Items (user list 2026-12-18) and triage (MEASURED file refs)
3. Sell deck-held copies at bazaar sell list (Play: new Bazaar.SellFromDeck; RE App:949 / Gl2D:1088; deck-minimum rule). Solo only; co-op (RogueScreens*/RogueSession:696-704) unchanged.
4. Worn-gear "You wear" strip on bazaar sell board + buy-replace prompt (Play: Bazaar.SellWorn/BuyGearReplacing; RE App:967-980 / Gl2D:1108+; fix stale comment Bazaar.cs:412). Solo only.
5. Gear hover tooltip glitch. App RunParts.GearTip (RunParts.cs:116-124) ToolTip, lines:int.MaxValue, width:300, PlacementMode.Top, no MaxHeight. Gl2D HoverTip.cs:63-84 / UiHost.cs:240-251 no height clamp. Reproduce (longest-text gear) before fix. Tests: GearHoverScreenTests + GearHoverGlTests.
6. Clear keeps gear worn, turns item cards off (ItemCardsOff) instead of unequipping. Play Runs.ClearDeck (Runs.cs:168-184, line 181-182 unequips today). Flip ItemCardSwitchTests:80 + ClearDeckTests + ClearDeckScreenTests/ClearDeckGlTests. Update Clear confirm + hint text in App + Gl2D deck editor.
8. Combine board ALWAYS shown at bazaar+campfire (solo + co-op, both games) with the plain line + "You have no 3 copies yet." when empty. RE App:716-753 / Gl2D:825-865; co-op RogueScreens.cs:503/:749, CoopShop.cs:124. Adjust CombineScreenTests:79 + CombineGlTests twin.
9. Combine choice hover shows resulting card (CardBrowser.ShowCardOnHover App / Gl2D equiv) in all combine panels (solo + co-op, both games). Tests assert every Combine_<id> has the hover.

## Batching (forced by shared-file RunEventPage.cs)
- Batch 1 (2 concurrent, disjoint files): W1 = item 5 (RunParts/HoverTip/UiHost); W2 = item 6 (Runs.cs + deck-editor UI).
- Batch 2 (1 worker): items 8 + 9 (RunEventPage combine panels + co-op screens).
- Batch 3 (1 worker): items 3 + 4 (Bazaar.cs sell logic + RunEventPage sell board).

## Status
- [DONE] Batch 1. Item 5 (hover tip) score 8/10 commit dd45872. Item 6 (Clear keeps gear) score 9/10 commit 186dadd. Both: 0-warning builds, touched test classes pass (item5: App GearHoverScreenTests 6, Gl2D GearHoverGlTests 5; item6: Play ClearDeck+ItemCardSwitch 13, App ClearDeckScreenTests 4, Gl2D ClearDeckGlTests 4), control-reverted. Pictures in scratchpad.
  - MEASURED (item 5): no starter-pack piece exceeds the screen on a game-size window (tallest tip 261px); real defect was WPF clipping/crowding + Gl2D overlap, NOT the scout's flicker loop. New shared Play\Roguelike\GearTipLayout.cs (pure geometry).
  - Item 6: Runs.cs:164-182 ClearDeck now sets ItemCardsOff instead of Unequip; strings in App/Gl2D BackpackPopup.cs + DeckEditor.cs.
- [DONE] Batch 2: items 8 + 9, score 9/10, commit 0691f03. Combine board always shown (solo RunEventPage + co-op RogueScreens, both games): heading + "3 copies of the same card (A) combine into its B or C version." + "You have no 3 copies yet." when empty; each Combine line hovers the upgrade card (CardBrowser.ShowCardOnHover). Added ClipHitTest to Gl2D RogueBoardPage scroll (taller board was stealing the Move-on button's clicks). Tests flipped+added with controls; App sweep 31 pass, Gl2D sweep 101 pass. MEASURED: panels returned null on empty before. Co-op combine action is RogueSession.cs ~734 (not 696-704) and needed no change; no separate Gl2D RogueScreens combine render (all in CoopShop.cs).
  - Dropped line: the removal-order sentence ("Copies outside your deck go first, then treasure, then the main deck.") was replaced by the single spec line — see Q2.
- [in progress] Batch 3: items 3 + 4 (sell deck-held copies + worn-gear sell strip & buy-replace).

### Deck-minimum note (item 3): no formal minimum exists in DeckRules (FullEnough=14 is a fill target for auto-fill, not a floor; the only hard rule is the empty-deck loss guard, Runs.DeckIsEmpty). So SellFromDeck floors at 1 card in the deck (main+treasure), as the brief directs.

## Questions (for the user)
- Q1 (item 5, minor UX): on a 1280x720 backpack, the gear hover tip lands over the Worn list because the bag rows reach the right edge (no room on the right, so it goes left). Acceptable, or should the backpack tip prefer above/below there? Shipped as-is (beside, clamped to screen).
- Note (not a question): stale comment at App BackpackPopup.cs:425 says Clear moves gear to the bag "does not travel in a party run" — now inaccurate after item 6; left as out-of-scope, no behaviour change.

## Commits (n-bazaar)
- 186dadd item 6: Clear keeps gear worn, turns item cards off.
- dd45872 item 5: gear hover tip beside item, clamped to screen.
