# ArcanaDuel content pack format

A content pack is one JSON object holding schools, spells, and (optionally) gear, decks, characters and encounters. Packs are loaded by
`ArcanaDuel.Content.ContentPackLoader`, validated, and mapped to the engine's Core types.
All content must be **original-authored** (see `PROJECT.md` section 1): the loader rejects any
pack whose `provenance` is anything else.

The canonical pack is [`starter-pack.json`](starter-pack.json). It is embedded in
`ArcanaDuel.Content` as a resource and exposed as `SampleContent.StarterPack`.

## Loading

```csharp
ContentPack a = ContentPackLoader.Load(jsonString);   // from text, no disk
ContentPack b = ContentPackLoader.Load(stream);       // from a UTF-8 stream, no disk
ContentPack c = ContentPackLoader.LoadFile(path);     // convenience wrapper over Load(Stream)
```

Any problem (bad JSON, wrong value types, unknown fields, rule violations) throws
`ContentValidationException`. Its `Errors` list holds **every** problem found, each naming the
offending record (for example `spell 'fire.zap': unknown school 'nowhere'`). Raw
`System.Text.Json` exceptions never escape the loader. A missing file raises the normal
`FileNotFoundException` from `LoadFile`.

## Conventions

- Field names are **camelCase**. Property-name matching is case-insensitive when reading, but author in camelCase.
- Unknown fields are an **error** (so a typo like `pip_cost` is caught rather than ignored).
- Every field below is **required** unless stated otherwise. A missing field is reported by name.
- Closed vocabularies (`type`, `targetMode`, `kind`) are **exact, case-sensitive** matches. The one exception is an
  encounter slot's `controller` (`ai` | `player`), which is read case-insensitively; author it lowercase (the writer does).
- Ids are free-form strings, unique within their kind (school ids among schools, spell ids among spells).
  The starter pack uses `school.spell-name` for spells.

## Pack

```json
{
  "id": "starter",
  "name": "Starter Pack",
  "provenance": "original-authored",
  "schools": [ ... ],
  "spells": [ ... ],
  "gear": [ ... ],
  "decks": [ ... ],
  "characters": [ ... ],
  "encounters": [ ... ]
}
```

| Field | Type | Rule |
|---|---|---|
| `id` | string | non-empty |
| `name` | string | non-empty |
| `provenance` | string | must equal `"original-authored"` |
| `schools` | array of school | present (may be empty); ids unique |
| `spells` | array of spell | present; ids unique |
| `gear` | array of gear | **optional** (absent or `null` = none); ids unique |
| `decks` | array of deck | **optional** (absent or `null` = none); ids unique |
| `characters` | array of character | **optional** (absent or `null` = none); ids unique |
| `encounters` | array of encounter | **optional** (absent or `null` = none); ids unique |
| `minionSpells`, `minions`, `shapes` | arrays | **optional**; see Minions and Shapes |

## School

```json
{ "id": "fire", "name": "Fire", "kind": "primary", "opposes": "ice",
  "identity": "Aggressive and quick: solid damage with burning damage over time." }
```

| Field | Type | Rule |
|---|---|---|
| `id` | string | non-empty, unique among schools |
| `name` | string | non-empty |
| `kind` | string | **optional**; `"primary"`, `"astral"` or `"shadow"` (exact, case-sensitive). Absent = `"primary"` |
| `opposes` | string | **optional**; the `id` of the school this one is opposed to. Absent = opposes none |
| `identity` | string | **optional**; one line, in our own words, describing the school's mechanical identity |

`kind`, `opposes` and `identity` are optional, so an old school written as just `{ "id": "x", "name": "X" }` still
loads (Core: `School.Kind` = `Primary`, `Opposes` = null, `Identity` = null). Opposition is **data only** in
W1 (no combat effect yet). The validator rejects, naming the school (`school 'fire': ...`):

- an `opposes` that names a school not in the pack;
- a school that opposes itself;
- a one-way opposition (A opposes B but B does not oppose A);
- an unknown `kind`.

### The 11 schools

The starter pack declares all eleven. Opposition is two-way and exists only in these three pairs.

| Kind | Schools | Opposed pairs |
|---|---|---|
| `primary` | `fire`, `ice`, `storm`, `myth`, `life`, `death`, `balance` | fire <-> ice, storm <-> myth, life <-> death (`balance` opposes none) |
| `astral` | `sun`, `moon`, `star` | none |
| `shadow` | `shadow` | none |

The cards of `shadow` cost shadow pips (`shadowPips`) and give shadow forms, pacts or pips. The cards of `moon` are polymorphs (`shapes`). The cards of `sun` go on other cards (effect `enchant`). `star` has two self-aura cards (`targetMode: "self"`; W2 made a wizard hold one aura at a time and beneficial auras self-only, which resolves the W1 gaps S1/S2). Every card number is logged in
[`docs/card-sources.md`](../docs/card-sources.md).

## Spell

```json
{
  "id": "fire.scorch-lance",
  "name": "Scorch Lance",
  "school": "fire",
  "pipCost": 3,
  "accuracy": 0.90,
  "targetMode": "singleEnemy",
  "effects": [
    { "type": "damage", "amount": 50 },
    { "type": "dot", "perTick": 10, "ticks": 2 }
  ]
}
```

| Field | Type | Rule |
|---|---|---|
| `id` | string | non-empty, unique among spells |
| `name` | string | non-empty |
| `school` | string | must be the `id` of a school in this pack |
| `pipCost` | integer | `>= 0` |
| `accuracy` | number | `0` to `1` inclusive |
| `targetMode` | string | `"singleEnemy"`, `"allEnemies"`, `"selfOrAlly"`, `"self"`, `"allAllies"`, `"ownMinion"`, `"enemyMinion"`, `"selectedEnemies"`, `"selectedAllies"` or `"otherAlly"` (exact, case-sensitive) |
| `shares` | array of three `{ "effects", "casterEffects"?, "better"? }` | only and always with `"selectedEnemies"` or `"selectedAllies"`: the same card on two, three and four picked ones (`effects` of the card itself is for one). Not together with `selfHits` or an X cost, and not with `also` and `better` both (rules: `docs/w101-reference/mechanics.md`, section 19) |
| `effects` | array of effect | at least one |
| `pve` | boolean | **optional**; may the card be used in PvE? Absent = `true` |
| `pvp` | boolean | **optional**; may the card be used in PvP? Absent = `true` |
| `pvpLevel` | integer | **optional**; the wizard level a card needs in PvP, `>= 1`. Absent = no level needed. An error when `pvp` is `false` |
| `casterEffects` | array of effect | **optional**; what lands on the caster once, after every target, when the spell lands ("then a shield on you"). Same shape as `effects`, and not empty when present. `damage`, `dot` and `reshuffle` are refused here. Maps to `Spell.CasterEffects` |
| `maxCopies` | integer | **optional**, `>= 1`; the most copies of this card a MAIN deck may hold, whatever the deck's own `maxCopies` is. The side deck is not checked. Absent = no card limit. Maps to `Spell.MaxCopies` |
| `also` | array of `{ "targetMode", "effects" }` | **optional**; what the card does to a whole team besides its own targets ("785-885 to one, then 330 to every enemy"). `targetMode` is `"allEnemies"` or `"allAllies"`, `effects` like the spell's own. It lands after `effects` (with `"first": true` before them) and before `casterEffects`. Maps to `Spell.Also` |
| `selfHits` | array of `damage` effects | **optional**; damage to the caster that comes before everything else ("hits you first for 200"). Not empty when present. Maps to `Spell.SelfHits` |
| `x` | boolean | **optional**; an X card: uses all pips, every number (`amount`, `percent`, `perTick`, `total`) is for each pip. `pipCost` must be 1, the fewest it can be cast with. Maps to `Spell.IsX` |
| `schoolPips` | array of school ids | **optional**; school pips that are part of the cost, next to `pipCost` plain ones' worth ("3 pips and 1 Death pip" = `pipCost` 3, `["death"]`). Not on an X card. Maps to `Spell.SchoolPips` |
| `shadowPips` | integer | **optional**, 1 or 2; shadow pips that are part of the cost. Maps to `Spell.ShadowPips` |
| `better` | `{ "needs", "effects", "one"?, "also"? }` | **optional**; what the card does INSTEAD of `effects` (and `also`) when its needs are met as it lands. `needs` as in `trade` below; all of them must be met, with `one: true` any of them. Maps to `Spell.Better` |
| `fusion` | `{ "of": [spell id, spell id], "school", "inDecks"? }` | **optional**; a wizard of `school` makes this card out of those two in a duel (rules: `docs/w101-reference/mechanics.md`, section 18). Two cards become only one thing for one school. No deck may hold the card, unless it says `inDecks: true`. Maps to `Spell.Fusion` |
| `versionOf`, `version` | spell id, `"B"` or `"C"` | **optional**, only together; this card is another version of that one (rules: `docs/w101-reference/mechanics.md`, section 21). Its id is that of the card with `.b` or `.c` after it, its name, school and `fusion` are the same. All versions share the copy limit of a deck, and each counts as the card in a fusion. Maps to `Spell.Family` and `Spell.Version` |
| `usedUp` | boolean | **optional**; a used copy is out for this duel, a reshuffle does not bring it back. Maps to `Spell.UsedUp` |
| `protects` | string | **optional**; `"helpful"` or `"harmful"`: the first removal of such a charm or ward that the card leaves takes only its protection. Maps to `Spell.Protects` |

`pve`, `pvp` and `pvpLevel` are checked by the engine when a duel starts, for a wizard that has cards (see "How a duel
draws cards"): a card that is not allowed in this kind of duel is left out of both of its decks, and in PvP so is a card
whose `pvpLevel` is above the wizard's level. PvE has no level check. The writer leaves out `pve` and `pvp` when `true`,
and `pvpLevel` when absent.

`casterEffects` and `maxCopies` (cards50 spec, section 1) are content rules and nothing in the duel engine reads
`maxCopies`: the loader checks it against every deck in the pack (the error names the deck and the spell: `deck 'deck.a':
spell 'fire.solo' has 2 copies in the main deck but the card's maxCopies is 1`), and the card text shows it as "one per
deck". `casterEffects` is validated exactly like `effects` (each error names the spell and the index, for example
`spell 'fire.zap' casterEffects[0]: ...`). The writer leaves out `casterEffects` when the spell has none and `maxCopies`
when it is not set.

`targetMode` is always explicit: the loader never infers it from the effects.
All of a spell's effects apply to the same target set (a Phase-1 engine rule).

| `targetMode` | Meaning |
|---|---|
| `singleEnemy` | one chosen enemy of the caster |
| `allEnemies` | every living enemy of the caster |
| `selectedEnemies` | one to four living enemies picked by the caster, who share the damage (`shares`) |
| `selectedAllies` | one to four picked members of the caster's team, the caster and defeated ones included (`shares`) |
| `selfOrAlly` | the caster or one chosen ally |
| `otherAlly` | one chosen ally, not the caster |
| `self` | the caster only, even if an ally is named (W2; beneficial auras use it) |
| `allAllies` | every living member of the caster's team, caster included (W2; e.g. a team-wide ward or heal) |

## Effects

Each effect is a tagged object: `{ "type": <discriminator>, ...fields }`. `type` is required and must be
one of the values below. Each type takes exactly the fields listed (no more, no fewer).
Percent fields are fractions: `0.30` means 30%.

| `type` | Fields | Core record | Meaning |
|---|---|---|---|
| `damage` | `amount` (int >= 0) **or** `min` + `max` (ints, `0 <= min <= max`), optional `school` (a school id: this hit is of that school, not of the card's; absent = the card's; `"random"` = rolled for each cast), optional `or` (array of further `damage` effects: one of them all is rolled for each cast), optional `drain` (number, above 0 and at most 1) | `DamageEffect` | direct damage; a range rolls once per cast (below). `drain` is the share of the damage dealt that heals the caster (`DrainPercent`; `0.5` = "heals the caster for half of the damage dealt"). The writer emits it only when set |
| `heal` | `amount` (int >= 0) | `HealEffect` | direct healing |
| `blade` | `percent` (number), optional `schools` (array of school ids), optional `perCharm` (number) with `mostCharms` (int >= 1): so much more for each helpful charm already there, for at most so many | `BladeEffect` | outgoing charm: next damaging cast x(1 + percent); matches only the listed schools when `schools` is present |
| `weakness` | `percent` (number), optional `schools` (array of school ids), optional `onBalance` (the percent when `schools` is `["target"]` and the target is a Balance wizard) | `WeaknessEffect` | outgoing charm on the target: next damaging cast x(1 - percent); matches only the listed schools when `schools` is present |
| `shield` | `percent` (number), optional `schools` (array of school ids), optional `onBalance` (the percent when `schools` is `["target"]` and the target is a Balance wizard) | `ShieldEffect` | incoming ward: next hit x(1 - percent); matches only the listed schools when `schools` is present |
| `trap` | `percent` (number), optional `schools` (array of school ids), optional `overTimeOnly` (`true`: only damage over time sets it off) | `TrapEffect` | incoming ward: next hit x(1 + percent); matches only the listed schools when `schools` is present |
| `dot` | `perTick` (int >= 0) **or** `total` (int >= 0, when it does not divide by `ticks`), `ticks` (int >= 1), optional `school` as for `damage` (not `"random"`), optional `atEnd` (`true`: all of it comes with the last tick) | `DotEffect` | damage at the start of the holder's turns. With `total` each tick is total / ticks, kept exact and rounded only at the very end |
| `hot` | `perTick` (int >= 0) **or** `total`, `ticks` (int >= 1) | `HotEffect` | healing in the same way |
| `aura` | `outgoingPercent` (number), `incomingPercent` (number), `rounds` (int >= 1); **or** `modifiers` (below), `rounds` | `AuraEffect` | timed changes to its holder. A new aura replaces the old one |
| `global` | `modifiers` (below) | `GlobalEffect` | the same changes for everyone in the duel, until another global replaces it. Use `targetMode` `"self"` |
| `charm` | `stat`: `"healing"`, `"accuracy"`, `"pierce"` or `"critical"`, `percent` (number, **signed**), optional `schools` | `CharmEffect` | changes the next heal, the next spell tried, or the next hit. Damage charms are `blade` and `weakness` |
| `dispel` | `kind`: `"charm"` or `"ward"`, optional `reach`: `"allHelpful"` or `"all"` | `DispelEffect` | remove the target's newest helpful charm or ward; with `reach` all helpful ones, or all of them, harmful ones too |
| `stun` | optional `rounds` (int >= 1, absent = 1) | `StunEffect` | target skips its next actions and gains one stun block (in PvP as many as there are opponents) |
| `prism` | `from`, `to` (school ids, `to` may be `"random"`), optional `charm` (`true`: on the caster instead of the target) | `PrismEffect` | the next hit of `from` counts as `to` from its place on |
| `absorb` | `amount` (int) | `AbsorbEffect` | a ward that takes this much damage, what is left stays |
| `counter` | `school` | `CounterEffect` | the target's next spell of that school is stopped, its pips are gone |
| `detonate` | optional `count`, `percent` (both 1 when absent) | `DetonateEffect` | ends the newest damage over time and deals the rest at once |
| `activate` | optional `count`, `percent` (both 1 when absent) | `ActivateEffect` | ends the newest healing over time of the target and gives the rest at once |
| `swap` | `what`: `helpfulCharm`, `harmfulCharm`, `helpfulWard`, `harmfulWard`, `healOverTime` or `damageOverTime`, optional `count` | `SwapEffect` | the newest of that kind of caster and target change places, up to `count` each way |
| `steal` | `kind`: `"charm"`, `"ward"`, `"overTime"` or `"pip"`, optional `count`, with `"overTime"` optional `rounds` (what is stolen lasts so many longer) | `StealEffect` | the newest helpful one goes from the target to the caster |
| `push` | `kind`: `"charm"`, `"ward"` or `"overTime"`, optional `count`, for wards optional `school` (it arrives as a ward of that school) | `PushEffect` | the newest harmful one goes from the caster to the target |
| `cleanse` | the same | `CleanseEffect` | the newest harmful one on the target is gone |
| `shorten` | optional `rounds` | `ShortenEffect` | every damage over time on the target that ticks loses a round |
| `pips` | `count` (int, not 0), optional `power` (`true`), `shadow` (`true`) or `school` (a school id, `"target"` = the target's, `"chosen"` = the one it collects) | `PipsEffect` | gives plain pips, or power, shadow or school pips; below 0 destroys pips |
| `trade` | `needs` (below), optional `times` (int >= 1, absent = 1), `then` (array of effects), optional `toCaster` (`true`), optional `splitsAt` (int >= 2) | `TradeEffect` | for each time the needs are met, up to `times`, `then` lands on the target or on the caster. What is taken is gone before the spell does anything else. `then` may be empty when something is taken. With `splitsAt` all it gives over time lands as one, and as two equal ones from so many times on; rounds of auras add up; of several minions the one comes that goes with the number |
| `oneOf` | `of` (two effects or more, no direct damage) | `OneOfEffect` | one of them is rolled for each cast, all with the same chance |
| `healWard` | `percent` (signed) | `HealWardEffect` | changes the next heal that comes to its holder |
| `lengthen` | `kind`: `"damage"` or `"heal"`, optional `count`, `rounds` (both 1 when absent) | `LengthenEffect` | the newest effects over time of that kind last longer |
| `openBlades` | optional `count` (absent = 1), `strength` (above 0, at most 1: the share of its percent each keeps), `otherSchool` (`true`: only blades that do not count for the school of the card) | `OpenBladesEffect` | the newest blades for one school count for every school from now on |
| `casterSchool` | `bySchool` (object: school id to array of effects) | `CasterSchoolEffect` | the effects for the school of the caster, nothing for a school that is not listed. Stands in `effects`, `also` or `casterEffects`, not inside another effect, not on a card with `shares`, and holds no `damage`, `dot`, `reshuffle`, `trade`, `oneOf`, `summon`, `polymorph` or `enchant` |
| `auraStep` | `steps` (array of `aura` effects with a `step` from 2 up) | `AuraStepEffect` | the aura of the target goes up: the one whose `step` follows takes its place. Nothing without an aura, with one without a `step`, or at the last one |
| `loseHealth` | `percent` (above 0, at most 1) | `LoseHealthEffect` | the target loses this much of its whole health, nothing changes it |
| `summon` | `minions` (ids), optional `upgrade` (`true`, with two ids) | `SummonEffect` | brings that minion for the caster. Several only on an `x` card (the first for 1 pip, the next for 2, and so on), in a trade with `splitsAt`, or with `upgrade`: the second comes when there is a minion already. Goes in `effects` with `targetMode: "self"`, or in `casterEffects` |
| `sacrifice` | none | `SacrificeEffect` | the minion it is cast on is gone; what it pays goes in `casterEffects` (`ownMinion`) |
| `restartMinion` | none | `RestartMinionEffect` | the minion begins its list again (`ownMinion`) |
| `borrow` | `count` | `BorrowEffect` | the minion helps the caster for that many of its turns (`enemyMinion`) |
| `swapAll` | none | `SwapAllEffect` | caster and target trade all charms, wards and over-time effects |
| `spike` | `percent`, optional `schools` | `SpikeEffect` | a ward: the next hit of these schools on its holder has that much more armor pierce |
| `enchant` | `enchant` (object, below) | `EnchantEffect` | the card is never cast: it is put on another card in the hand and changes it. The only effect of its spell, with `pipCost` 0 and `targetMode` `"self"` |
| `pact` | `what` (as in `needs` below), `percent`, optional `on`: `"caster"` | `PactEffect` | a shadow pact: on three turns of the caster one of these goes from the target (or the caster), or the pact costs the caster this much more of their health at its end |
| `taunt`, `pacify` | `rounds` | `ThreatEffect` | computer wizards and minions go for the target first, or leave it alone |
| `beguile` | none | `BeguileEffect` | the next spell of the target works for the side of the caster |
| `confuse` | `percent` | `ConfuseEffect` | the chance that the next spell of the target finds anybody |
| `guardian` | `percent` | `GuardianEffect` | the target comes back once with this share of its health |
| `absorbToBlade` | `percent`, `school` | `AbsorbToBladeEffect` | the newest absorb becomes a blade of that school: this share of what it could still take, in percent |
| `polymorph` | `shape` (an id of `shapes`), `rounds` | `ShapeEffect` | the caster is that for so long. Stands alone on a card for `self` |
| `randomShape` | `shapes` (ids of `shapes`, at least one), `rounds` | `RandomShapeEffect` | each target becomes one of them, rolled for each (one that is one of them already becomes another one). For boss cheats |
| `losePips` | none | `LosePipsEffect` | the target loses all plain, power and school pips; shadow pips stay. For boss cheats |
| `giveCard` | `spell` (a card or a boss spell id) | `GiveCardEffect` | a treasure card of that spell comes into the target's hand (its shape's while it has one); nothing when the hand is full. For boss cheats |
| `breakShape` | none | `BreakShapeEffect` | the target's polymorph ends now; nothing without one. For boss cheats (the gift card that frees a wizard) |
| `stunBlock` | optional `count` (int >= 1, absent = 1) | `StunBlockEffect` | the target gets stun blocks, each stops one stun |
| `reshuffle` | none | `ReshuffleEffect` | every ordinary card in the caster's discard pile goes back into its main deck; the spell must have `targetMode` `"self"` (an error otherwise). The used card is out for the duel |

`modifiers` is a list of at least one `{ "stat", "percent", "school"?, "incoming"? }`: `stat` is `damage`, `healing`, `accuracy`, `pierce`,
`critical`, `powerPip`, `block`, `stunResist`, `drain` (more healing from drains of `school`), `intercept` (takes that share of the damage of teammates) or `turn` (hits of `school` become `to`); `percent` is signed (`0.25` = +25%); `incoming: true` (only damage, healing, pierce and drain, the last two not in a `global`) changes what the holder takes instead of
what it deals; `school` limits it: outgoing to spells of that school, incoming damage to hits of that school.

More for single types: `damage` takes `backfires` (the chance that this hit strikes the caster) and `perTargetPip` (`true`: the amount is for each pip the target has). `aura` takes `form` (`true`: a shadow form, it stands
beside an aura) and `pipFromRank` (a pip for each spell of the other side that lands on its holder and costs at least that many; with `power` a power pip). `aura` also takes `step` (int >= 1, see `auraStep`)
and `doublePipEvery` (int >= 2: of the pips of a round its holder gains under it every second, or third, comes double). `global` takes `hitCap` (int >= 1: while it is in force no direct hit does more;
with it `modifiers` may be `[]`).

`enchant` is one of these: `damage` or `healing` (int, shared by all hits or heals of the card), `accuracy` and/or `pierce` (only on a card that can fizzle), `blade`, `trap` or `shield`
(added to each), `protects` (`"helpful"` or `"harmful"`: the first removal takes only the protection), `cloaks` (`true`: the other side does not see what it is), `delay` (`"before"` or `"after"`
the card of the next turn) with `morePips`, or `from` (a spell id) with `into` (a whole spell that is in nobody's card list). Rules: `docs/w101-reference/mechanics.md` section 17.

`needs` is a list of `{ "what", "count"?, "on"?, "take"?, "atMost"? }`. `what`: `helpfulCharm`, `harmfulCharm`, `anyCharm`, `helpfulWard`, `harmfulWard`, `anyWard`,
`healOverTime`, `damageOverTime`, `helpfulAura`, `harmfulAura`, `anyAura`, `stunBlock`, `stun`, `health` (in percent of all of it), `hanging:<school>` (charms, wards and damage over time of that school
on everybody in the duel; only with `take: "nothing"` and without `on`). `count` is 1 when absent. `on`: `"caster"`, `"either"` (both together, the caster's first), absent =
the target. `take`: absent = as many as were asked for, `"all"`, or `"nothing"` (it only has to be there; a must for `stun` and `health`). `atMost: true`: no more than `count`.

`"caster"` in `schools` or in a modifier's `school` means the school of whoever casts the card ("+35% damage taken of your school").
`"target"` in `schools` of a charm or ward means the school of the wizard it lands on.

### Ranged damage and school-filtered charms/wards (W2)

- **`damage` range.** Give either `amount` (a fixed hit) **or** both `min` and `max`. `min` without `max` (or the
  reverse), both `amount` and a range, neither, `max < min`, or a negative `min` are all rejected, each error naming
  the spell. `min == max` loads as a fixed amount. A range rolls **one** `IRandom` value per cast, right after the
  accuracy roll, shared by every target and every ranged damage effect of that cast; it maps to
  `min + round(t * (max - min))`. A fixed amount consumes no roll. The writer emits `min`/`max` only for a real
  range and `amount` otherwise.
- **`schools`** (optional, only on `blade`, `weakness`, `shield`, `trap`). An array of declared school ids. **Absent
  means universal**: the charm/ward matches a hit of any school, exactly as before W2, so older packs load unchanged.
  An empty array is read as universal too. A listed id that is not a declared school is rejected, naming the spell
  and the id; `schools` on any other effect type is rejected as "not valid for effect type". A non-matching charm or
  ward is neither applied nor consumed. The writer emits `schools` only when the list is non-empty.
- **Target modes `self` and `allAllies`.** See the table above. Any other value (including `Self` with a capital) is
  rejected with the full vocabulary listed.

Example of each shape:

```json
{ "type": "damage",   "amount": 100 }
{ "type": "damage",   "min": 295, "max": 355 }
{ "type": "damage",   "amount": 160, "drain": 0.5 }
{ "type": "blade",    "percent": 0.30 }
{ "type": "blade",    "percent": 0.35, "schools": ["ice"] }
{ "type": "trap",     "percent": 0.30, "schools": ["fire", "ice", "storm"] }
{ "type": "dot",      "perTick": 20, "ticks": 3 }
{ "type": "aura",     "outgoingPercent": -0.20, "incomingPercent": 0.20, "rounds": 2 }
{ "type": "dispel",   "kind": "ward" }
{ "type": "stun" }
{ "type": "reshuffle" }
```

## Minions

Two optional lists of the pack (rules and sources: `docs/w101-reference/mechanics.md`, section 17). `minionSpells` holds spells only minions cast, written like any spell; no deck may hold them.
`minions` holds the minions:

| Field | Type | Meaning |
|---|---|---|
| `id`, `name`, `school` | string | as everywhere |
| `rank` | integer | `>= 1`; its health is 2.82 x rank x level of its wizard |
| `ways` | array of lists of turns | at least one; with several, one is rolled. All have the same number of turns with a spell; after that many casts it leaves |

A turn is `{ "spells": [ids], "pick"?, "aim"? }`, and `{}` is a rest. `pick`: `"any"` (default), `"new"` (one it has not cast yet) or `"first"` (the first in the list that can be done).
`aim` says who gets a good spell: `"wizard"` (default), `"either"` or `"self"`.

## Shapes

`shapes` holds what a polymorph turns a wizard into (rules and sources: `docs/w101-reference/mechanics.md`, section 20). Its own attacks are in `minionSpells`.

| Field | Type | Meaning |
|---|---|---|
| `id`, `name`, `school` | string | as everywhere |
| `maxHealth` | integer | its whole health |
| `powerPipChance`, `critChance`, `blockChance` | number | 0 to 1, 0 when absent |
| `resist` | object, school id to number | what it takes less |
| `modifiers` | as for `aura` | everything else: more damage of its school, a weakness to a school |
| `cards` | array of `{ "spell", "copies" }` | its whole deck |

## Gear

Gear is an equippable bundle of additive stat bonuses. It maps to `ArcanaDuel.Core.Gear`.

```json
{
  "id": "gear.brinestitch-vest",
  "name": "Brinestitch Vest",
  "modifiers": { "maxHealth": 80, "blockRating": 4, "resist": { "ice": 0.08 } }
}
```

| Field | Type | Rule |
|---|---|---|
| `id` | string | non-empty, unique among gear |
| `name` | string | non-empty |
| `modifiers` | object | optional; absent = a neutral piece (every bonus 0, no resist) |
| `tier` | string | optional: `common`, `uncommon`, `rare` or `legendary`. Absent = common, but uncommon for our crowns pieces (an id `custom.gear.<pool>-<slot>-c-l<level>`) |

Every `modifiers` field is optional; an absent one is neutral (0, or no entry for `resist`).

| Modifier | Type | Range check |
|---|---|---|
| `maxHealth` | integer | **none** (can be large) |
| `accuracyBonus` | number | **none** (deliberately unclamped, per the stat-aggregator pin) |
| `critChance` | number | `-1` to `1` inclusive |
| `blockChance` | number | `-1` to `1` inclusive |
| `pierce` | number | `-1` to `1` inclusive |
| `powerPipChance` | number | `-1` to `1` inclusive |
| `resist` | object, school id -> number | every key must be a declared school id; every value `-1` to `1` inclusive. Below 0 it takes resist away; what is below 0 in the end is a weakness |
| `critRating`, `blockRating` | number | `0` or more, no top: ratings, not chances (`CriticalCurve`). The gear of this pack uses these, not `critChance` and `blockChance`. In a pool file a chance (a decimal, as the website and older files write it) becomes a rating of 100 times as much when it is read |
| `critRatingBySchool`, `blockRatingBySchool` | object, school id -> number | every key must be a declared school id; every value `0` or more |
| `stunResist` | number | `-1` to `1` inclusive: the chance that a stun does nothing, on top of an aura |
| `archmastery`, `shadowRating`, `pipConversion` | number | `0` or more, no top: ratings, the first two on top of what the level gives |
| `pipConversionBySchool` | object, school id -> number | every key must be a declared school id; every value `0` or more |

The magnitude check is on each piece, not on the summed total (summing and clamping is the
stat aggregator's job). Unknown modifier names are an error like any other unknown field, but
`resist` keys are free-form in JSON, so they are checked against the pack's schools by the validator.

## Decks

A deck is the cards a wizard brings to a duel: a main deck and a side deck of treasure cards. It maps to
`ArcanaDuel.Core.Deck`. A character with a deck draws its hand from it (see "How a duel draws cards").

```json
{
  "id": "deck.fire-starter",
  "name": "Kindling Deck",
  "school": "fire",
  "cards": [ { "spell": "fire.spark", "copies": 3 }, { "spell": "fire.triple-tinder", "copies": 2 } ],
  "sideDeck": [ { "spell": "fire.triple-tinder", "copies": 1 } ],
  "maxCards": 14, "maxCopies": 3, "maxTreasure": 5
}
```

| Field | Type | Rule |
|---|---|---|
| `id` | string | non-empty, unique among decks |
| `name` | string | non-empty |
| `school` | string | must be the `id` of a school in this pack |
| `cards` | array of card | present (an empty list is accepted) |
| `cards[].spell` | string | must be the `id` of a spell in this pack |
| `cards[].copies` | integer | `>= 1` |
| `sideDeck` | array of card | **optional**; the treasure cards, same shape as `cards`. Absent = none |
| `maxCards` | integer | **optional**, `>= 1`; most cards in the main deck, copies counted. Absent = `14` |
| `maxCopies` | integer | **optional**, `>= 1`; most copies of one spell in the main deck, summed over entries. Absent = `3` |
| `maxTreasure` | integer | **optional**, `>= 0`; most cards in the side deck, copies counted. Absent = `5` |
| `maxSchoolCopies` | integer | **optional**, `>= 1`; most copies of one spell of the deck's own school, in place of `maxCopies`. Absent = `maxCopies` counts for every school |
| `about` | string | **optional**; one sentence for the player, shown on the deck page |

Every deck is checked against its limits, the starter ones (14 / 3 / 5) when it gives none: the errors name the deck.
The copy limit does not apply to the side deck, only its size limit does. A spell's own `maxCopies` also binds the main
deck (copies summed over entries), whichever limit is smaller. `copies` expands to that many separate cards
when a duel starts. A deck's `school` is not cross-checked against its spells' schools. The writer leaves out
`sideDeck` when empty and each limit when it is the default.

**Ready-made decks.** A deck whose id starts with `deck.wizard-` is offered to every player on the deck page and is used by the computer
wizards of its school (in PvP only when every card may be used there; a deck that mostly hits all enemies only against two or more). There are ten for each school.
The first of a school is what a new player starts with. The limits a player's own deck keeps to are in `src/ArcanaDuel.Play/Decks/DeckRules.cs`.

## Characters

A character is a named build: school, level, base stats, equipped gear, an optional deck, and optional
overrides. It is the data face of `ArcanaDuel.Core.CharacterBuild`, resolved against the pack's own gear and
decks, and exposed as `pack.Characters` / `pack.CharacterById(id)` (a `CharacterDef`: `Id` + `Build`).

```json
{
  "id": "char.cinder-adept",
  "name": "Cinder Adept",
  "school": "fire",
  "level": 2,
  "healthPerLevel": 40,
  "base": { "maxHealth": 500, "startingPips": 3, "resist": { "ice": 0.05 } },
  "gear": [ "gear.hearthwool-cowl", "gear.lantern-ring" ],
  "deck": "deck.fire-starter",
  "overrides": { "startingPips": 2 }
}
```

| Field | Type | Rule |
|---|---|---|
| `id` | string | non-empty, unique among characters |
| `name` | string | non-empty (becomes the combatant's name) |
| `school` | string | must be the `id` of a school in this pack |
| `level` | integer | optional, default `1`; when present must be `>= 1` |
| `healthPerLevel` | integer | optional, default `0` (max health gained per level above 1) |
| `base` | object | **required** |
| `gear` | array of string | optional; each entry must be the `id` of gear in this pack (order is kept) |
| `deck` | string | optional; must be the `id` of a deck in this pack (absent = a deckless combatant: any spell) |
| `overrides` | object | optional (see below) |
| `roguelike` | object | optional (see "Enemies of a roguelike run"); absent = the character is no enemy of a run |

`base` and `overrides` share one stat shape; every field is optional except `base.maxHealth`.

| Stat | Type | `base` check | `overrides` check |
|---|---|---|---|
| `maxHealth` | integer | **required**, `>= 1` (so a built combatant never throws) | `>= 1` where present |
| `startingPips` | integer | `>= 0` where present | `>= 0` where present |
| `startingPowerPips` | integer | `>= 0` where present | `>= 0` where present |
| `accuracyBonus` | number | none (unclamped, like gear) | none |
| `critChance` | number | `-1` to `1` inclusive | none |
| `blockChance` | number | `-1` to `1` inclusive | none |
| `pierce` | number | `-1` to `1` inclusive | none |
| `powerPipChance` | number | `-1` to `1` inclusive | none |
| `resist` | object, school id -> number | every key a declared school; every value `-1` to `1`; below 0 is a weakness (`-0.45`: it takes 45% more, and pierce changes nothing about it) | every key a declared school; values **not** range-checked |
| `critRating`, `blockRating` | number | `0` or more | no effect, as `damageBoost` (only `base` has them) |

`overrides` is the pillar-4 escape hatch: each override **replaces** the aggregated value (base + level + gear,
then clamped) verbatim and is not re-clamped, so its tuning numbers are deliberately not range-checked. The only
override checks are the impossible values above (`maxHealth` below 1, negative pips; rulings Q10 and Q14),
which would otherwise crash when the combatant is built instead of failing at load. Its `resist`
keys must still be declared schools, because a typo there would otherwise be silently ignored. A missing
`overrides` means no overrides at all. Aggregation order is base, level, gear, clamp, then overrides.

Deliberately lenient: a character's `school` is not cross-checked against its deck's school, and
`healthPerLevel` is not range-checked. Load-time checks cover impossible values only: `level >= 1`,
`maxHealth >= 1`, and pips `>= 0` (each error names the character, for example
`character 'char.full': overrides.startingPips must be >= 0 (was -1)`).

### Enemies of a roguelike run

A character with a `roguelike` block is an enemy of a floor of a roguelike run (C6 of 0.8.4.2; the 17 `rogue.*` characters of floor 1). `ArcanaDuel.Play`'s `RunEnemies` picks the seats of a fight from them.
`{ "kind": "regular", "arc": 1, "xp": 435, "bandFrom": 1, "bandTo": 3 }`: `kind` is `regular`, `elite`, `miniboss` or `boss`; `arc` the floor, 1 to 5; `xp` what a win over it gives (at least 1);
`bandFrom` / `bandTo` (both or neither, `bandFrom` at least 1, `bandTo` not below it; neither = the character's own `level`) the levels of the floor's map it is met at. The character is always built at its OWN `level` and
`base.maxHealth`, wherever on the map it stands. `"lastRows": true` (a regular or an elite, user 2026-12-20): its band lies above its arc's last map rows, and it is met on the last two rows
(14 and 15) too, at its own level with its whole deck. The block maps to `CharacterDef.Roguelike` (`RoguelikeInfo`) and is written back by the writer; every character without it is as before.

## Encounters

An encounter is a named layout of two teams of slots. A slot is a character plus who controls it. It maps to
`ArcanaDuel.Content.EncounterDef` (`Id`, `Name`, `TeamA`, `TeamB`, each a list of `EncounterSlot`), exposed as
`pack.Encounters` / `pack.EncounterById(id)`.

```json
{
  "id": "enc.crossfire",
  "name": "Crossfire",
  "teamA": [ { "character": "char.cinder-adept", "controller": "player" },
             { "character": "char.brine-warden", "controller": "ai" } ],
  "teamB": [ { "character": "char.gust-skirmisher", "controller": "ai" },
             { "character": "char.ashen-brawler", "controller": "ai" } ]
}
```

| Field | Type | Rule |
|---|---|---|
| `id` | string | non-empty, unique among encounters |
| `name` | string | non-empty |
| `teamA`, `teamB` | array of slot | each **required** and **non-empty** (a duel needs a combatant on each side) |
| `teamA[].character` | string | must be the `id` of a character in this pack |
| `teamA[].controller` | string | `"ai"` or `"player"` (case-insensitive) |
| `format` | string | **optional**; `"pve"` or `"pvpAlternating"` (exact, case-sensitive). Absent = `"pve"`. Stored as `EncounterDef.Format` (Core's `DuelFormat`) |
| `teamA[].wizard` | boolean | **optional**; only allowed on an `ai` slot, whose character must have a deck. `true` = the AI draws cards from that deck like a player. Absent = `false` (a creature) |

`format` says how the duel is meant to be run: the caller passes it to the engine (below). The writer leaves out
`format` when it is `pve` and `wizard` when it is `false`.

Slot order is combatant order: it drives the engine's interleaved turn order (A[0], B[0], A[1], B[1], ...).

Deliberately lenient (descriptive, not rules): the ai/player **mix** is not constrained (all-ai, all-player,
and PvE/PvP layouts are all valid), and the same character id may appear in several slots or on both sides
(each slot builds its own combatant).

### Running an encounter: `EncounterBuilder`

```csharp
var (state, controllers) = EncounterBuilder.Build(pack, pack.EncounterById("enc.crossfire"), playerControllers);
var outcome = new DuelEngine(rng).Run(state, controllers);
```

- Combatants are built in slot order, one fresh `Combatant` per slot.
- `ai` slots get a new `GreedyAiController` whose candidate spells are the character's **deck cards in deck
  order**. A character with **no deck** falls back to **every pack spell, in pack order**.
- `player` slots take their controller from `playerControllers`, a dictionary **keyed by character id**. A
  missing dictionary or missing key throws an `ArgumentException` naming the encounter and the character. One
  controller instance serves every player slot that shares a character id.
- A `player` slot whose character has a deck, and an `ai` slot with `wizard` set, get a **fresh `CardPiles`** each:
  the main deck is `deck.cards` with copies expanded in deck order, the side deck is `deck.sideDeck` the same way, and
  the level is the character's `level`. Any other slot has no cards: an `ai` slot without `wizard` is a creature (it
  picks from its list with no limit and never runs out), and a player slot with a deckless character is free to cast
  anything.
- **Run the duel with the encounter's format:** `engine.Run(state, controllers, format: encounter.Format)`. The builder
  does not filter cards; the engine does that when the duel starts.
- Building draws no randomness, and every call returns fresh combatants (no state leaks between duels).

## How a duel draws cards

This is what the engine does for a combatant that has cards; the rules in full are in `docs/w3-spec.md`.

- **Start.** Cards not allowed in this kind of duel are left out of both decks (`pve`, `pvp`, and in PvP `pvpLevel`
  against the character's level). The opening hand is 7 random cards from the main deck, or all of it if it is smaller.
- **Refill.** Back up to 7, random cards from the main deck: in PvE at the start of each round, in alternating PvP right
  after the wizard's own turn. Every draw is a random card from what is left, so a returned card lands somewhere random.
- **A turn.** Cast a card from the hand, or pass. Discarding is free (any number, during your own selection), and a
  wizard holding fewer than 7 may draw one random treasure card per draw from the side deck, castable the same turn
  but not discardable that turn.
- **After a cast.** It lands: an ordinary card goes to the discard pile, a treasure card or a used `reshuffle` card is
  out for the duel. It fizzles: an ordinary card goes back into the main deck, a treasure card into the side deck. The
  cast never happens (pass, stun, target already defeated, cannot pay): the card stays in the hand.
- **Reshuffle** returns every ordinary card in the discard pile to the main deck; the hand is untouched.
- **No cards left:** the wizard can only pass; the duel goes on.
- **Dice:** a draw uses one roll; there is no roll when nothing is chosen (a refill that takes the whole rest of the
  main deck, a treasure draw from a one-card side deck). The order against the other rolls is in `PROJECT_DECISIONS.md`.

## Saving and loading

`ContentPackWriter.Serialize(pack)` (or `SaveFile(pack, path)`) writes a resolved pack back to this same JSON
format, so `pack -> Serialize -> ContentPackLoader.Load` reproduces the pack, including characters and
encounters (teams, slot order, controller kinds, character, gear and deck references). Output is indented
camelCase with null members omitted.

**Scope:** what persists is the pack's **definitions**, the encounter definition included. **Live mid-duel
state is out of scope (Q13):** health, pips, charms, wards, auras, over-time effects, stun and the RNG stream
position are not saved. A saved encounter starts fresh from `EncounterBuilder.Build`.

## What a pack does not contain (yet)

Jewels and pets are not part of the format. They have no engine consumer yet and arrive with the
phases that use them. Adding a content kind means adding a DTO, validator rules and a mapper
arm in `ArcanaDuel.Content`; Core stays free of serialization.

## Tuning numbers

The 18 original spells (ten of them now take the numbers of their own school's spell, see below), the gear, decks and characters carry placeholder numbers until a
later step re-sources them to W101 values (rulings Q3 and Q16). The 20 W1 sample cards (myth, life, death, balance, star) carry W101-sourced numbers (ruling Q16), each
logged in [`docs/card-sources.md`](../docs/card-sources.md). The golden tests pin the resulting math; do not
retune without updating them.

The starter pack holds **113 spells** (18 legacy, 20 W1, 21 W2 school charms and wards, 1 W3 Reshuffle card, 53 cards of the cards50 spec, see the end of this section). Every primary school has one school-specific
blade, trap and shield; the only blade with no `schools` filter is `balance.warband-edge` (all allies, +20%).

**The borrowed-number swap (2026-12-03, `docs/borrowed-card-swap.md`).** Ten older Fire, Ice and Storm cards had taken their numbers
from another school's spell. Each now takes a spell of its own school, numbers copied from the source, names and text ours. Seven
ids changed with their card: `fire.ignite` -> `fire.triple-tinder`, `fire.war-fervor` -> `fire.ember-plume`, `ice.mend` ->
`ice.rimeball-lob`, `ice.rejuvenate` -> `ice.whiteout-squall`, `storm.shatter-ward` -> `storm.loosened-grip`, `storm.still-air` ->
`storm.thunderhead-verdict` and `storm.smothering-air` -> `storm.charged-front`; `fire.spark`, `fire.smolder` and
`fire.wildfire-sweep` keep theirs. The three starter decks keep their copy counts with the new ids. Fire, Ice and Storm no longer
have a heal, a self aura or a shield remover among these ten (correct for these schools). Every moved golden is re-derived in
[`docs/card-swap-golden-changes.md`](../docs/card-swap-golden-changes.md).

The cards50 spec (section 2) also changed the levels of four cards that stay: `storm.arc-edge` has `pvpLevel` 20,
`fire.hearthguard` and `storm.bolt-buckler` have no level, and `balance.tally-reset` has `pvpLevel` 20 and `maxCopies` 1.

W3 added `pve`/`pvp`/`pvpLevel` to the spells (19 have a `pvpLevel`, 12 have `"pvp": false`, none has `"pve": false`; the
rest are allowed everywhere with no level; each from the card's wiki page, see [`docs/card-sources.md`](../docs/card-sources.md)),
the Reshuffle card `balance.tally-reset` ("Tally Reset": Balance, 4 pips, 100%, `self`, one `reshuffle` effect, PvP level 20 and
one per deck since the cards50 spec), and gave each of the three starter decks one Reshuffle, a side deck of three cards (one repeats a charm or ward
from the main deck) and the default 14 / 3 / 5 limits. `enc.fire-vs-ice` has `"format": "pvpAlternating"`; the other two
encounters are PvE. Counts after the cards50 spec (below): 11 schools, 113 spells, 5 gear, 10 decks, 12 characters, 4 encounters.

**The cards50 spec (2026-12-03, `docs/cards50-spec.md`, sections 4 and 5).** 53 new cards (Fire 5, Ice 9, Storm 7, Myth 5, Life 9, Death 8,
Balance 10), each carrying the numbers of a Wizard101 spell of its own school (spell and sheet label per card in
[`docs/card-sources.md`](../docs/card-sources.md)). They use the new fields: four drain cards (`"drain": 0.5`, heals the caster for half of the damage dealt, on a `damage` effect:
Marrow Leech, Moth-Eaten Regent, Midnight Usher, Raven Parliament), seven cards with `casterEffects` (the six "Sentinel" golem cards
that put two wards on you after the hit, and False Epitaph, a big trap on the enemy and a small one on you). Only `balance.tally-reset`
has `maxCopies`. A ward on two schools is two `shield` effects, one per school; a trap or blade "on any school" has no `schools`.

Seven level 50 wizards follow the five older characters: `char.barnaby-toastwick` (Fire), `char.philomena-mittenshaw` (Ice),
`char.quentin-kettledrum` (Storm), `char.odalys-pennywhistle` (Myth), `char.hortensia-buttercrumb` (Life), `char.mortimer-sconeworth`
(Death) and `char.tobias-pennyweight` (Balance). Each is level 50, no gear, `maxHealth` the level 50 value of its school
(1493, 2019, 1200, 1500, 1980, 1774, 1853; the `base` is the finished health, `healthPerLevel` is 0), `powerPipChance` 0.4 and
no other stat, with its own deck `deck.wizard-<school>`: 14 main cards and 5 side cards (14 / 3 / 5), its own blade, trap and shield, at
least two attacks of 3 pips or less, an attack of 5 to 7 pips, one Reshuffle, and treasure cards of its own school. After the PvP
filter at level 50 every deck keeps at least 13 of its 14 cards and 8 or 9 attacks. `enc.wizards-duel` is a PvP 1 against 1 (Barnaby as the
player, Philomena as a computer wizard with `"wizard": true`). The 60 older cards, three starter decks, five characters and three
encounters are unchanged. `docs/cards-preview.html` is built from this pack by `python docs/tools/build_cards_preview.py`.
