# RJW-SexSlaveCraft Quick Start Guide

**RimWorld 1.7 · SSC 2.5.7 development guide.** The stable package contains SSC 2.5.6 for 1.7 and SSC 2.4.1 for 1.6. [Download 2.5.6](https://github.com/RavenHu001/RJW-SexSlaveCraft/releases/tag/v2.5.6)

[2.5.7 Desire Beasts and pods](#ssc-257) · [2.5.6 Crystal facilities, collars and prisoners](#ssc-256) · [2.5.5 Books, crystals and decay](#ssc-255) · [2.5.4 Training, hypnosis and Corruption](#ssc-254) · [2.5.3 unbound slaves](#ssc-253) · [2.5.1 PNA mist](#ssc-pna-mist) · [2.5.1 release notes](Docs/Releases/2.5.1/2.5.1发布说明.md#english) · [2.5.0 Training Management](#ssc-250) · [2.5.0 notes](Docs/Releases/2.5.0/2.5.0发布说明.md#english) · [2.4.10 pet paths](#ssc-2410) · [2.4.10 release notes](Docs/Releases/2.4.10/2.4.10发布说明.md#english)

<a id="ssc-257"></a>

## 2.5.7 development · Desire Beasts and Conversion Pods

- **Command a Desire Beast.** At the Command stage, have your Master approach a tame, flesh-bodied animal in your colony and use **Shape Desire Beast**. Right-click to order hauling while undrafted. Draft the animal to move, attack, rescue or capture. Direct orders bypass training requirements. Autonomous work still requires vanilla training. Success starts a five-day cooldown.
- **Combine treatments.** With Biotech, research **Targeted Control of Depravity Crystals** and check the four follow-up projects. Existing pods hold 200 regular PNA. Choose from six mental and six physical treatments across both tabs, then review the total cost and recovery time.
- **Manage a Broodmother.** Conception supports vanilla, RJW and menstrual cycle pregnancies, including eligible adult animal targets. Only success triggers the seven-day cooldown.
- **Handle simultaneous Submission Breakdowns.** Invitations skip busy trainers. Approval reserves the trainer for that session. Unbound pawns seek the nearest eligible trainer within 15 cells. Bound pawns ask only their Master.

[Costs and controls](PLAYER_GUIDE_EN.md#ssc-257)

[2.5.7 development notes](Docs/Releases/2.5.7/2.5.7发布说明.md#english)

<a id="ssc-256"></a>

## 2.5.6 · Crystal facilities, collars and prisoners

**Your first Master.** Select a free colonist with no Master qualification, imprint or SSC role. Right-click the Seed of Desire on the ground and choose **Use Seed of Desire**. In **Training → Overview**, set the role to **Master**. Open the **SexSlaveCraft** research tab and research **Training**. The first quest, delivery letter and all 30 research descriptions in 2.5.6 include a **How to play** section.

- Open **SexSlaveCraft** in Architect. Preview the lamp’s coverage before building. With Biotech, the conversion pod offers free stasis and four basic treatments. Check the PNA cost and recovery time before starting.
- A new crystal collar maintains Corruption and blocks new breakdowns. Enable active hypnosis or allow breakdowns separately. Remote PNA injection uses the collar’s own charges.
- Colony prisoners now appear in the risk alert. Approved sessions can start unbound progression. A new bond requires a Binding Ritual.

[Recipes, controls and prisoner rules](PLAYER_GUIDE_EN.md#ssc-256)

**During a Submission Breakdown**, daily Training pauses. Keep an eligible trainer free within 15 tiles. Bonded pawns need their own Master. Approve the **Begging for training** letter and let the trainer finish the job. If you miss it, you can try again during a later breakdown. [Cooldowns and missing letters](PLAYER_GUIDE_EN.md#ssc-breakdown-retry)

<a id="ssc-255"></a>

## 2.5.5 · Books, crystals and decay

1. Allow the **Book of Depravity** in a reading policy or order a pawn to read it. It provides recreation and builds the same hypnosis effect as Depravity Gel.
2. Research **Depravity Crystal Processing**. Turn two units of gel into a crystal at an art bench. Forge a necklace to halve both decay rates or build an ornament for nearby meditators.
3. Inspect both rates under Health. New settings default to 10% daily Corruption decay. Saved settings are preserved. Binding Rituals now award progress before vanilla enslavement. Unbound mood entries show their source.

[Recipes, effects and existing saves](PLAYER_GUIDE_EN.md#ssc-255)

<a id="ssc-254"></a>

## 2.5.4 Training, hypnosis and Corruption

Binding Rituals choose from RJW interactions that fit the participants. If the selected daily Training action is unavailable, RJW tries an alternative for that job. Eligible non-Master trainers can train an unbound pawn at stage zero. First binding through a ritual still requires an assigned Master. Depravity Gel applies shared hypnosis. Four sources record Corruption during play and apply it once when the scene ends. [2.5.4 release notes](Docs/Releases/2.5.4/2.5.4发布说明.md#english)

<a id="ssc-253"></a>

## Unbound slaves and binding in 2.5.3

These rules apply to RimWorld 1.7. The package also includes the Corruption, imprint, Submission Breakdown and culture work registered under 2.5.2.

- Corruption can reach 100% at any stage. Bound and unbound pawns share four stages, with stage minimums of 10%, 30%, 50% and 90%. Completed progression events can advance at most one stage.
- Submission Breakdown is enabled by default when no preference has been saved. Eligible pawns at full Corruption can enter it after cooldown. Its request letter lets you approve the applicable initial formation, binding or progression result for that single Training job. Eligible SSC Masters and Training Officers offer different outcomes.
- An SSC Master can bind an unbound pawn through an approved breakdown request or Binding Ritual at the pawn's existing progress. Daily Training grants ordinary rewards without creating a new bond.
- Manual release and confirmed Master death convert the pawn to an unbound state at the same progress. Release applies two days of work speed ×0.75, mood −8 and a rebinding cooldown.
- Personality Gel preserves unbound progression and remaining release-effect time. The effect pauses in gel and resumes after implantation. A saved former Master is checked when the personality is implanted.
- Formal unbound pawns use automatic stage behavior and sensitivity, and participate in the relevant culture checks. Automatic Training skips already downed targets so rescue can proceed.

[2.5.3 release notes](Docs/Releases/2.5.3/2.5.3发布说明.md#english) · [Full implementation and acceptance](Docs/Development/Completed/无主性奴/README.md)

<a id="ssc-250"></a>

## Training Management in 2.5.0

Select one pawn and click **Training** to open the movable window. It follows single selection on the map or colonist bar. Set identity in **Overview**, manage trainers in **Relationships**, and set permissions, poses and schedules on the corresponding pages.

Drag a candidate's handle into the assigned roster to add them. Drag an assigned trainer back to remove only that assignment. Use the card to locate a trainer or enable their Training work. Existing single-trainer assignments migrate when a save loads. Daily Training allows one active job per trainee, even when several trainers can take it.

[2.4.9: emitters and PNA maintenance ](#ssc-249)

**Version 2.4.9 — released 2026-11-02.** [Download](https://github.com/RavenHu001/RJW-SexSlaveCraft/releases/tag/v2.4.9). Full All gate: **52 suites, 6535/6535 cases passed**; resource checks 2/2, orchestration 56 and scope isolation 75 passed. ZIP and SHA-256 verified as the latest stable release. No new game session or installation sync was performed; historical batch records retain their dates and scope.

[2.4.8: Broodmother, imprints and management](#ssc-248)

[2.4.7: new controls and compatibility](#ssc-247)

**2.4.8 — 2026-10-31.** Broodmother, personality imprints, frequency sources, Hollow needs and trainer convenience. [Download v2.4.8](https://github.com/RavenHu001/RJW-SexSlaveCraft/releases/tag/v2.4.8). New work targets 1.7; 1.6/Common remain frozen at 2.4.1. About/source version attributes and rebuilt runtime metadata are aligned to 2.4.8. Scoped acceptance, the complete release gate and upload receipts are recorded separately.

[2.4.6: personal abilities and romance controls](#24-246-personal-abilities-and-romance-controls-17-unreleased)

[New in 2.4.4: culture, ritual points and cosmetics](#22-244-culture-and-cosmetic-reshaping-17-development-only)

> The 2.4.8 sections retain their released scope; this guide now also covers the 2.4.9 development additions described above.

[Project home](README.md) · [Player reading order](Docs/Players/README.md#english-reading-order) · [中文快速入门](读我，玩法介绍.md) · [Complete guide](PLAYER_GUIDE_EN.md)

**Upgrade note:** 1.7 removes the old Basic PNA Launcher, its projectile, recipe and dedicated research. Saves referencing those definitions have no migration path. Replace the old mod folder completely when upgrading.

## 1. What the Mod Does

SexSlaveCraft (SSC) is built around this progression:

1. Designate Masters and sex slaves.
2. Use ordinary Training to raise Corruption and develop body parts.
3. Perform the Binding Ritual to establish a bond and advance the `Sex Slave Chain` health stage.
4. Choose Bus, Cow, Training Officer, Pet Cat, Pet Dog, Combatant, Broodmother or the Pet Rabbit and Pet Fox paths in RimWorld 1.7 in 2.4.10.
5. Extract a pawn's personality into Personality Gel, edit it, or implant it into a Hollow.
6. Attempt Semi-gelatinization or Full Gelatinization.

Required mods:

- Harmony
- RimJobWorld (RJW)

Binding Rituals and their stage-progression route require Ideology. Royalty is optional; when installed, basic Training research requires a techprint supplied by a Seed of Desire or the separate vanilla Training techprint.

## 2. Getting Started

### Master qualification entry (2.4.0)

This section covers the Seed of Desire, personal qualification and Master progression released in 2.4.0.

On an eligible load, if the save has never successfully created its initial quest, `Training` is unfinished and the player has no living, non-Hollow SSC Master, a free quest offers **1 Seed of Desire**. Accept it for delivery by drop pod to a home map. Reloading does not repeatedly grant the automatic quest. Later seeds come from quest and ancient ruin rewards; caravans, settlements and orbital traders do not stock seeds for purchase.

Have a pawn who is not an SSC Sex Slave and has not acquired permanent qualification use the seed. Success consumes one and permanently unlocks Master selection for that personality; **it does not change the current identity**. With Royalty, it also supplies missing techprints for `Training`, which still requires normal research. Without Royalty it grants personal qualification only. The separate vanilla research techprint remains usable, but does not grant personal Master qualification.

Direct Master selection is disabled by default. When enabled, it permits selection without permanent qualification, but supplies neither permanent qualification nor research techprints. Use a seed first, or explicitly enable direct selection to bypass the qualification requirement. The pawn's Training tab and personality gel card both show **“Master qualification: acquired / not acquired”**, with tooltips explaining the distinction. Qualification transfers with personality gel; clones do not inherit it. Existing bond restrictions still apply to identity changes.

The item description includes practical instructions in parentheses: select an unqualified pawn who is not an SSC Sex Slave, right-click the seed, choose "Use Seed of Desire", then select Master in the Training tab. If additional seeds are difficult to obtain, load a map and click "Debug: spawn Seed of Desire" in SSC mod settings; the pawn debug Gizmo switch is not required. New or missing settings default to direct selection off; explicitly saved choices are preserved.

Settings offer two testing/recovery buttons: spawn one seed, or trigger the initial free quest. Spawning places an item directly; the quest button creates a claim quest and cannot duplicate another unfinished claim quest.

### Master growth and panel (2.4.0)

Becoming a Master creates a four-stage progression record. Personally completing daily training grants **1 experience**; a complete binding ritual grants **3**. Interruptions grant none, and Trainer Officer work gives no proxy experience to its owner. Fully trained targets still provide practice. View experience in the Master panel; the health tooltip shows descriptions and bonuses. The 2.4.0 thresholds are 0/12/40/100 total experience. Growth transfers with personality gel. Leaving the Master role preserves experience and suspends bonuses while hiding the entry from the normal health tab. Returning to the role displays the original stage.

The health entry is named “Symbiosis of Desire”, with Budding, Awakening, Command and Ascendance stages. Hover for the stage text and bonuses. The Master panel names the next stage. Crossing a threshold through practice or debug experience produces a message targeting the Master; loading, personality insertion and returning to the Master role do not report level-ups.

The bonuses are Consciousness, Sight, Hearing, Social Impact and Injury Healing. The highest stage grants +40/+30/+30 percentage points, ×1.20 and ×1.50 respectively. Injury Healing accelerates both natural and tended wound recovery.

The Master training tab shows stage, total experience and progress toward the next stage. Hover over the bonus summary for values. Damage sharing is configured here and remains saved in the bridle: without a bridle the toggle is disabled, but a temporary lack of eligible recipients does not prevent changing the preference. The former damage-sharing Gizmo is removed.

### Step 1: Research Training

`Training` is the entry point for the mod. Complete it before trying to configure pawns. With Royalty, supply any missing techprint using a Seed of Desire or the vanilla Training techprint first. Direct Master selection bypasses personal qualification, not research or techprint requirements.

The 2.4.3 low-tech route on 1.7 lowers existing research without industrial requirements while retaining material, skill, techprint and body conditions. After PNA Concentration, campfires/stoves can turn **10 normal PNA into 1 PNA Plus** (work 600, Cooking); compatible tables supporting vanilla simple meals receive the recipe automatically. Drug labs retain 5→1 and 20→4 efficiency.

### Step 2: Assign a Trainer

Give at least one free colonist the `Master` identity and enable `Training` work. Masters always qualify as trainers. A Sex Slave can turn on `Is a trainer` after researching Training Officer Specialization, becoming a free colonist with a valid Master bond and Chain stage 3 or higher, selecting Training Officer, and reaching 20% progress. An active Final Training Officer also qualifies after switching specialization. Unset pawns never qualify.

Training Officer feedback has three parts (introduced in 2.3.9 and retained in 2.4.0):

- **Duty memory:** an active Officer completing daily Training or a whole Ritual gains +3 mood for one day. Further completions refresh one memory. Disabling appointment or losing eligibility does not immediately remove an earned memory; it expires naturally.
- **Appointment and trust:** the actual Master has +5 opinion of their bound, active Officer, while the Officer has +5 opinion and +3 steady mood toward that Master. These three effects are conditional thoughts, not memories. They disappear when conditions fail, return without accumulating, and are not stored in personality gel. Temporary work suspension, downing or travel does not cancel appointment.
- **Receiver feedback:** Training performed by an active Officer grants a separate weakened memory set (K=0.5); the Master's original set remains unchanged.

A good trainer generally has:

- high Social skill;
- good physical condition;
- a positive relationship with the target;
- usable RJW sex parts.

### Step 3: Configure the Target

Select the intended target and open the `Training` tab:

1. set `Pawn Identity` to `sex slave`;
2. enable `Allow Training`;
3. select an `Assigned Pose`;
4. optionally add eligible trainers in **Relationships**.

The target may be a colonist, prisoner, or vanilla slave, but must pass RJW's sex-target eligibility checks. 2.3.9 also requires SSC `Sex Slave` identity for automatic Training, forced Training, Binding Rituals and new trainer assignments. Vanilla slave status cannot replace it. Set the SSC role first, then assign the Master who will perform the first bond; a Chain is not required beforehand. Daily Training still uses its own enable switch, timetable and cooldown; rituals do not inherit those conditions.

### Step 4: Start Training

Trainers may take the job automatically. You can also right-click the target and order it manually.

Daily Training has a nine-hour cooldown after a daily or approved session grants its regular rewards. Missing a request does not start this cooldown.

### Self-training

An SSC Sex Slave with a `Sex Slave Chain` has a separate `Allow Self-training` permission, enabled by default for new and existing saves. Select that pawn and right-click the pawn to choose an available solo act. Automatic self-training can branch only from an RJW automatic masturbation candidate: when both permissions are available, the four Chain stages select self-training at 30% / 55% / 80% / 50%. When ordinary masturbation is denied but self-training is allowed, the candidate becomes self-training.

Completion grants Corruption and a dedicated one-day mood memory, subject to the current Chain cap. It does not start ordinary Training cooldown or create a bond. Denying ordinary masturbation produces different ongoing moods depending on whether self-training remains allowed. In this first version, genes that forbid masturbation also block self-training.

### Bond Overview (2.4.3, 1.7 only)

Select a Master and open Training to see member counts and portraits; the adjacent command selects available, valid bound members on the current map. A slave's Master portrait locates and selects the Master. Use the magnifying glass to reach Relationships for a manageable single selection. Hover over portraits for names and details. Normal viewing reads existing relationships without automatic global scans or repairs. See the [completion record](Docs/Development/Completed/主从关系概览完成核对.md).

## 3. What Training Provides

Ordinary Training can:

- increase Corruption;
- change the target's opinion of the trainer;
- create mood memories;
- reduce a prisoner or colonist's will;
- develop the body part associated with the selected act;
- contribute to Bus or Cow systems.

Training quality is mainly affected by:

- the trainer's Social skill;
- the target's opinion of the trainer;
- genital size compatibility;
- vanilla slave status;
- the target's Corruption and chain stage.

A high-Social Master is also the best choice for the Binding Ritual.

## 4. Corruption and the Bond

Corruption represents how deeply the target has been trained.

Once Corruption reaches the first bond threshold:

- the Master receives `Sex Slave Bridle`;
- the target receives `Sex Slave Chain`;
- the chain records the target's owner;
- the Master gains `Libidinal Resonance Field`;
- ownership restrictions and rebellion suppression begin.

Bound pawns cannot switch SSC identity until their binding is explicitly removed. A Master with remaining bound slaves is also locked; the Sex Slave trainer toggle remains available. Shared-bed permission can also apply before binding when a valid trainer is assigned.

2.3.9 does not infer SSC identity from old enable settings, assignments or Corruption. An Unset pawn without a Chain can be set to Sex Slave normally. If an Unset pawn retains a valid historical Chain, click `Restore historical sex slave role` on the Training tab and confirm. Recovery restores only the role, preserving ownership, saved Training settings and growth. The option is unavailable for invalid historical relationships. Old tasks with an ineligible receiver stop; growth remains, and a restored pawn needs a new task.

The default daily Corruption decay rate rose from 2% to 10% in 2.5.5. Existing settings are retained. You can disable it or adjust it from 0% to 20%. Check [natural decay](PLAYER_GUIDE_EN.md#62-daily-decay) for Sex need, opinion, body development and equipment effects.

The current Chain stage brakes Corruption at the next threshold: the first stage can reach 30%, the second can reach 50%, and the third can reach 90%. After reaching a threshold, a Binding Ritual resolution is still required to advance the Chain stage.

## 5. Binding Ritual

The Binding Ritual is the main way to advance the Chain health stage. The Sex Slave trait is synchronized only from highest-ever Corruption and is not used as a gameplay predicate.

### Setup

1. Add `Binding Ritual` to the colony ideology.
2. Set the ritual leader's `Pawn Identity` to `Master`.
3. Set the target's identity to `sex slave`.
4. Assign the ritual leader as the target's trainer.
5. Choose a reachable ritual location.

In the setup window, the gold whip marks host candidates and the purple collar marks SSC Sex Slave candidates. Icons show basic eligibility: hover for pairing, body and reachability requirements. A slash means unavailable; a check means assigned. A qualified Sex Slave trainer can have both icons. The whip indicates host/trainer duty rather than ownership. First bonding requires the assigned Master; for existing bonds, the actual Master or an eligible assigned trainer may host under the current permission rules. Stable 2.3.8 added candidate hints only; 2.3.9 checks SSC Sex Slave identity during actual selection, startup, execution and outcomes. A candidate icon still does not mean all requirements have passed.

### Ritual Sequence

A complete ritual performs six acts:

1. Handjob
2. Footjob
3. 69
4. Boobjob
5. Anal
6. Vaginal

All six phases must finish. An interrupted ritual does not receive the final SSC outcome.

Starting with 2.2.10, cancellation or departure of the Master or target releases the ritual lock.
Daily training can resume subject to its usual eligibility, schedule, and cooldown rules.
A new ritual starts at phase one; phase changes and save/load within the same active ritual preserve progress.

### Improving Ritual Quality

- use a Master with high Social skill;
- invite more spectators;
- improve room Impressiveness;
- avoid repeating the ritual within three days.

Both protagonists are excluded from the audience. The preview uses assigned spectators; the final bonus counts eligible spectators who watched at least half the ritual's actual elapsed time. A spectator who leaves after meeting that threshold still contributes. The bonus ranges from +0% at zero to +20% at ten, with linear interpolation; the result also lists the factor when nobody qualifies.

A completed Binding Ritual can:

- grant a large amount of Corruption and full-body development;
- reduce will;
- advance the Sex Slave Chain;
- synchronize the Sex Slave trait milestone mapped from highest-ever Corruption;
- attempt ritual enslavement;
- create a special Master/Perfect Sex Slave relationship at high opinion.

## 6. Body-part Training

Research `Body-part Training` before ordinary Training can grant body-part experience.

| Act | Developed part |
|---|---|
| Handjob, Mutual Masturbation | Hands |
| Footjob | Feet |
| Oral | Mouth |
| Boobjob | Breasts |
| Vaginal, Fingering, Fisting, 69 | Genitals |
| Anal, Rimming | Anus |

The six development tracks broadly provide:

- `Corruption Mark (Hands)`: work, shooting, and weapon handling;
- `Corruption Mark (Feet)`: movement, dodge, and carrying capacity;
- `Corruption Mark (Mouth)`: social impact, trade, and conversion;
- `Corruption Mark (Breasts)`: beauty, animal work, and Permanent Lactation;
- `Corruption Mark (Vagina)`: rest recovery, pain resistance, and Purple Aphrodisiac Nanofluid production;
- `Corruption Mark (Anus)`: healing, immunity, and pain resistance.

The Binding Ritual develops all six tracks at once.

## 7. PNA and Lactation

### Purple Aphrodisiac Nanofluid

At maximum genital development, a pawn begins producing `Purple Aphrodisiac Nanofluid`.

It is used for:

- direct ingestion;
- crafting medieval PNA weapons, or concentrating it for industrial/spacer weapons; the old Basic PNA Launcher and its dedicated research are removed without save migration (frozen 1.6 is unchanged);
- producing `Purple Aphrodisiac Nanofluid Plus`;
- Personality Excretion;
- Full Gelatinization Surgery.

Current 2.4.1 rules: normal/PNA Plus ingestion uses one unit, adding 20/70 load points without nutrition. Ordinary bodies have five escalating stages, with collapse from 97%. Positive input reaching full load first creates addiction; vanilla recovery takes about ten days without new input, and withdrawal mood is -18.

Effective-Chain pawns instead receive five positive activation/mood stages without ordinary addiction. Masters are immune to drug effects. Binding/unbinding preserves load; PNA states remain with the body. Completing an ordinary RJW paired act with a normal producer adds +2% load, +10% to an existing need and base +0.01 existing addiction (+0.21 at terminal load). SSC training, rituals, personality excretion, solo acts and vanilla Lovin are excluded. See the [full PNA rules](PLAYER_GUIDE_EN.md#11-pna-items-and-basic-pna-launcher).

<a id="medieval-pna-weapons-17-development-branch"></a>

### Medieval PNA Weapons (2.4.3, 1.7 only)

After Basic PNA Application, complete the 800-point Primitive PNA Weapons research. It does not require concentration research. Craft the short spear or recurve bow at a fueled/electric smithy; the blowpipe also supports a crafting spot.

The spear delivers fluid at melee range, the blowpipe favors repeated close-to-medium-range shots, and the recurve bow favors longer, more accurate shots. Crafting consumes normal PNA; there is no refilling or separate ammunition item. A fresh qualifying open wound is required to apply the drug. Injuries remain and can still be fatal; Masters resist the drug, while effective-Chain targets receive activation. These weapons do not heal.

The weapon info card shows baseline **PNA potency: 15% / 6% / 10%** with a hover explanation. Ranged projectiles leave purple trails; spearhead glow signals contact, including a fully blocked hit. An inverted purple heart signals accepted drug input. See [full weapon rules](PLAYER_GUIDE_EN.md#116-medieval-pna-weapons-and-visual-feedback).

### Industrial PNA Weapons (2.4.3, 1.7 only)

After Primitive PNA Weapons, PNA Concentration and Machining, complete the 1600-point Industrial PNA Weapons research. Craft the **short whip, repeating needle gun and precision needle rifle** at a machining table, using concentrated PNA. Baseline potency is **18% / 8% per needle / 20%**; the repeater fires three needles. No separate ammunition, gas or fluid refills are needed.

A qualifying fresh wound is still required; armor and consciousness resistance affect delivery, and wounds remain potentially fatal. The short whip has dedicated poses and a contact afterimage; accepted drug input shows an inverted heart. Both guns have dedicated needle art, purple trails and pneumatic sounds. See [industrial rules](PLAYER_GUIDE_EN.md#117-industrial-pna-weapons).

### Spacer PNA Weapons (2.4.3, 1.7 only)

After Industrial PNA Weapons and Fabrication, research **PNA Shape Control** for 3000 points at a high-tech research bench connected to a multi-analyzer. Craft the **silk whip, pulse gun and projector gun** at a fabrication bench using concentrated PNA. Baseline potency is **20% / 10% per pulse / 25%**; the pulse gun fires three shots. No refilling or separate ammunition is required.

Spacer main attacks do not wound current Masters. Valid Chain-bound targets absorb the input without wounds or ordinary armor wear and can repair one eligible injury immediately, with budgets of **1 / 0.5 / 1.25 injury-severity points**. Shields and cover still intercept attacks. Ordinary targets retain normal armor resolution and low physical damage, which can still be fatal. Ordinary gun-butt attacks deliver no PNA and receive no spacer protection or repair.

All weapons use normal quality scaling for damage and armor penetration; potency and repair budgets do not scale with quality. Industrial/spacer whip working ends bypass the dodge of non-hostile valid Chain-bound targets without adding a new melee threat; attackers can still miss, and industrial whip wounds remain. Shared physical damage does not carry PNA. See [spacer rules](PLAYER_GUIDE_EN.md#118-spacer-pna-weapons).

### Permanent Lactation

High breast development grants `Permanent Lactation Phase`.

- milk production consumes nutrition;
- production stalls during starvation;
- lactation can be disabled from the Training tab;
- Cow Specialization requires Permanent Lactation Phase.

When Cow Specialization is active, completed sex scenes accelerate milk production and specialization progress.

<a id="ssc-pna-mist"></a>

### PNA mist shells, traps and emitter (2.5.1, RimWorld 1.7)

- Research **Industrial aphrodisiac nanofluid weapons**, then make **PNA mist shells** at a machining table and load them into a mortar. Research vanilla **IEDs** as well to build **PNA mist traps**. Both instantly add **25 percentage points** of PNA load to eligible targets reached by the burst within five cells. The burst deals zero physical damage.
- Research **Precision electrothermal mist**, then build the **PNA mist emitter** under **Misc**, connect it to power and refuel it with **ordinary PNA**. Set the radius (5–10 cells) and mode independently. In the same room, Low settles toward a natural equilibrium and sustained exposure on High can reach 100%. After leaving the area or switching the device off, existing load wears off normally. [Full rules and operating costs](PLAYER_GUIDE_EN.md#ssc-pna-mist)

## 8. Bus Specialization

Complete `Bus` research, then select `Bus` in the Training tab.

Bus Specialization:

- applies its two reception defaults after binding and forces them when profile overrides are enabled; initiation and Training remain separate;
- gains progress from sex with someone other than the owner;
- triggers special events after trading as the negotiator;
- improves trade, negotiation, Social Impact, and Talking.

After a pawn-to-pawn trade, the negotiator may:

- initiate consensual sex;
- be raped by the trader;
- be released without sex.

Higher Corruption makes the consensual outcome more likely, reaching 100% at 20% Corruption. The Bus pawn must personally negotiate a successful trade with an actual exchange; cancelled or empty trades and orbital trade ships do not trigger this mechanic. Both pawns must be available, within 15 cells on the same map, and pass the relevant RJW and reachability checks.

Reaching 100% does not directly create `Final Bus Specialization`. Use the Personality Gel workflow described below.

## 9. Cow Specialization

Cow Specialization requires:

- `Milking Specialization` research;
- `Sex Slave Chain` health stage 2 or higher (severity at least 30%);
- `Permanent Lactation Phase`.

Cow progress comes from produced or consumed milk and adds an extra milk reservoir.

Tradeoffs:

- reduced movement;
- reduced Manipulation;
- increased Vulnerability.

Benefits:

- faster milk production;
- Beauty at higher stages;
- rapid milk acceleration after sex.

At 100%, use Personality Excretion and Personality Gel editing to obtain `Final Cow Specialization`.

## Combatant Specialization

Combatant training uses purple nanofluid to reshape the body and nervous system for melee and ranged combat. Complete Combatant research and set the pawn's SSC identity to Sex Slave on the Training tab. No bound master or chain stage is required.

1. Gain progress through completed daily Training, full Binding Rituals and direct kills. Training by the bound master grants extra progress. Slaughter and indirect deaths do not count.
2. Basic bonuses begin at 20%; stronger bonuses and ongoing damage reduction begin at 50%. Switching specializations preserves progress.
3. Once training is complete, extract the personality gel, finalize it at a sculpting table, and implant it.
4. Final bonuses stay with the personality. While drafted, activate Combat Overdrive to stimulate the body's nanomachines for a brief combat boost.

Check health conditions for specific attributes. Overdrive lasts 1 in-game hour and has a 4-hour cooldown starting on activation. Undrafting does not end an active buff. Final achievements transfer with the personality; active Overdrive and the old ability's cooldown do not.

Combatant health labels use lavender, with a brighter final state. Training Officers use teal, or muted gray-green when the final state is disabled. Final Bus and Cow names appear once each. Combat Overdrive has a dedicated female-silhouette icon with a ringed leather collar and violet neural accents.

See the [full Combatant reference](PLAYER_GUIDE_EN.md#how-does-combatant-progress) for formulas and attributes.

<a id="ssc-2410"></a>
## Pet Cat and Dog (2.3.7)

**2.4.10 adds Rabbit and Fox and revises Cat and Dog passives.** [Download 2.4.10 revision](https://github.com/RavenHu001/RJW-SexSlaveCraft/releases/tag/v2.4.10-r2)

To select Cat or Dog, set SSC identity to Sex Slave, complete Training and the matching pet research, and check that the pawn has no final pet specialization. Selection requires neither a bound master nor a chain stage. In v2.4.9, Cat gains movement speed and melee dodge. In 2.4.10, Cat gains movement speed and hunting stealth at 20% and 50%. Dog improves taming and training at 20%, 50% and 80%, and 2.4.10 adds plant work speed. Ordinary direction changes retain separate progress, and ordinary effects apply only to the current path.

Completed daily Training and full Binding Rituals give the current ordinary pet path shared progress. A current ordinary Cat gains 1 percentage point after successful affection toward its actual bound master; ordinary completion, any final pet specialization or another current path prevents this reward. Dog affection grants no progress. Actual animal training interactions and taming attempts give ordinary Dogs distinct progress; failed training rolls count as attempts, while cancellation before an interaction gives no training reward.

Cat and Dog progress uses one decimal place: 99.5%–99.8% remains incomplete. At the shared completion threshold, the progress line reads "Training complete; ready to finalize". Hover over it for the steps: extract personality gel, process it into a final Cat or Dog at a sculpting table, then implant it. Ordinary completion does not directly grant a final ability. The 1.7 development build allows one final specialization across Cat, Dog, Rabbit and Fox; final bonuses, abilities and affection remain after switching to a non-pet training path.

SSC 2.4.10 opens Pet Rabbit. After Training and Pet Rabbit research, an SSC Sex Slave can gain progress by cleaning, cooking and completing Training. When ordinary training is complete, extract personality gel, finalize it at a sculpting table and implant it to gain the final cleaning and cooking bonuses.

Pet Fox opens after Training and Pet Fox research. Every 100 research bench points grants 0.25 percentage points of progress. Each completed tend on another humanlike patient grants 0.10 percentage points. Final Fox can use Emergency Bandaging to approach an injured ally and tend all currently treatable wounds without medicine, with a one-day cooldown.

| Final ability | Use and effect |
| --- | --- |
| Cat: Gentle Comfort | Select another conscious player-faction humanlike pawn anywhere on the same map. Walk onto its cell and soothe it for two seconds with hearts. At completion, recover its current mental state, or grant +8 mood and ×1.10 global work speed for half a day if it has no mental state and has a mood need. Reapplication refreshes encouragement. All current mental states can be recovered; catatonic breakdown is not treated. Both effects share a one-day cooldown. |
| Dog: Animal Training | Select an eligible factionless or player-owned animal on the same map and instruct it on its cell for two seconds. Directly tame a wild animal, or fully complete one currently eligible, checked training item for a player-owned animal using vanilla priority, including retraining a decayed item. Preserve the animal's master. Both branches share a one-day cooldown and require no extra food or materials. Cancellation, an invalid target or no valid training item starts no new cooldown. The ability grants no extra animal-work progress or work follow-up event. |
| Rabbit: Careful Cooking (2.4.10) | Self-cast while cooking. For four game hours, cooking speed gains an extra ×1.50, and qualifying meals finished during the effect are protected from preparation-related food poisoning. One-day cooldown. |
| Fox: Emergency Bandaging (2.4.10) | Approach an allied humanlike patient on the same map and tend their currently treatable wounds without medicine. Downed patients are eligible. A successful cast starts a one-day cooldown. |

Cat and Dog abilities work while drafted or undrafted. Their targets must be conscious; ordinary sleep can be interrupted and conscious downed targets are allowed. Animal Training also excludes mental states and dryads. The caster must be able to reach the target's cell.

Ordinary affection starts automatically when both pawns are idle, awake and within about 2.9 cells. The pet approaches its actual bound master, pauses for two seconds and shows progress, facing and hearts. Success gives the master +5 mood for six hours, with one memory maximum, and starts a one-day affection cooldown. Work, combat, sleep and player commands prevent automatic interruption. Cancellation grants neither rewards nor a completion cooldown.

After successful affection, ordinary and effective final Cats/Dogs may initiate a consensual follow-up with their actual bound master. Both must be humanlike, biologically at least 18 and adult under RJW rules. When SSC permission and RJW consensual/quick-hookup settings, body eligibility, desire, pair willingness and cooldowns allow it, make one 20% roll for that completed affection. A miss, refusal or failure preserves affection rewards; it does not search for another partner, reroll or force an interaction. New commands during preparation cancel it and preserve the new jobs. There is no extra affection progress or new pair cooldown. In-game acceptance of this follow-up is still pending.

## 10. Final Specializations

Bus, Cow and Combatant follow the same finalization workflow:

1. complete ordinary training in the chosen specialization;
2. perform Personality Excretion on that pawn;
3. obtain Personality Gel containing the specialization data;
4. process the gel at a sculpting table;
5. implant the edited gel into a Hollow.

Final specialization does not upgrade the original body directly.

## 11. Personality Excretion

### Preparation

After researching `Personality Excretion`, schedule `Induce Personality Excretion` from the Health tab.

The target receives `Preparing Personality Excretion`. It progresses naturally, while Anal sex accelerates it.

### Extraction

At 100% preparation:

1. use a colonist with Training work enabled;
2. right-click the target;
3. order Personality Excretion;
4. complete the fixed Anal scene.

After completion:

- Personality Gel spawns on the ground;
- the original body becomes a Hollow;
- the Hollow loses normal identity and social function;
- the Hollow enters a short shutdown period.

Deeper Sex Slave Chain stages produce higher-grade gel:

- `Personality Gel`
- `Basic Personality Gel`
- `Advanced Personality Gel`
- `Perfect Personality Gel`

### Stored Data

Personality Gel stores the source pawn's:

- name;
- skills and passions;
- memories and direct relations;
- backstories;
- ordinary personality traits and their degrees, including ordinary traits temporarily suppressed by genes;
- current Corruption, historical maximum Corruption, and bound Master;
- highest-ever Corruption and its derived Sex Slave trait milestone;
- Bus or Cow data.

It stores personality rather than flesh. It does not copy the receiving body's appearance, age, genes, or body parts.

## 12. Personality Implantation

1. Select Personality Gel.
2. Open its personality-card tab.
3. Choose `Assign Target Hollow`.
4. Wait for a colonist with Training work enabled, or manually order insertion.

Implantation takes 600 ticks. The Hollow waits while retaining its posture and sleep, and both pawns must remain within touch range. Losing contact or a valid target interrupts the procedure before personality transfer or gel consumption.

Successful implantation:

- consumes the gel;
- restores the stored identity data;
- restores Corruption, bond, skills, memories, specialization, and any Master qualification/growth stored with the personality;
- applies `Personality Implantation Adaptation Syndrome` for about one day.

Implantation replaces ordinary personality traits with the gel's snapshot, including when returning to the original body. The receiving body's genes and their traits remain intact; the Sex Slave trait is rebuilt separately from highest-ever Corruption. New gels exclude gene-granted traits, while older gels restore saved entries without knowing their original sources. A missing trait snapshot rejects implantation and preserves the gel. See the full guide for details.

## 13. Semi-gelatinization

After researching `Partial Gelatinization`, schedule `Semi-gelatinization Surgery` on an arm or leg.

The process creates a race:

- Adaptation reaches 100% first: the modification succeeds;
- Severity reaches 100% first: the limb is destroyed.

Higher Corruption strongly improves Adaptation.

Success produces:

- `Gelatinized Arm`: better Manipulation and armor, plus healing for injuries on that arm;
- `Gelatinized Leg`: better Moving and armor.

Parts with `Semi-gelatinization in Progress` are also preferred targets for redirected Master damage.

## 14. Full Gelatinization

Full Gelatinization is a high-risk endgame conversion.

Requirements:

- `Full-body Gelatinization` research;
- a Hollow with `Personality Excretion (Complete)`;
- Industrial medicine and Purple Aphrodisiac Nanofluid Plus;
- a skilled doctor.

Success depends on:

- Corruption;
- Hands, Feet, Mouth, Breasts, Genitals, and Anus development.

Only 100% Corruption and 100% in all six tracks guarantee success.

On success, `Full Gelatinization Complete`:

- removes most previous non-SSC, non-RJW health conditions;
- greatly improves Manipulation, Moving, Consciousness, armor, and regeneration;
- can tint the body translucent purple.

If Severity wins, the pawn is erased completely and leaves no recoverable corpse.

## 15. Benefits for the Master

Masters have [four-stage Symbiosis of Desire growth](#master-growth-and-panel-240), bond-based Libidinal Resonance Field bonuses, and configurable damage sharing. These provide personal progression, bond benefits and damage redistribution respectively.

### Libidinal Resonance Field

The field becomes stronger as the Master binds more sex slaves and their average Corruption rises.

It improves:

- Manipulation;
- melee hit and dodge;
- Move Speed;
- pain resistance;
- negotiation and Social Impact at high stages;
- incoming damage at the highest stage.

### Damage Sharing

Configure `Damage Sharing` in the Master growth panel on the Training tab. Its preference remains stored in `Sex Slave Bridle` and defaults to enabled; the old standalone Gizmo is removed.

When enabled, eligible bound sex slaves on the same map absorb most incoming damage for the Master. Higher-Corruption slaves carry more weight.

Execution, surgery, EMP, and most toxic damage are not redirected.

<a id="desire-infestation"></a>

### Bestow Bliss

Combine sexual skill with actively controlled aphrodisiac nanomachines to bestow unparalleled bliss during intimacy, gradually increasing Corruption and reshaping the recipient's body to become more sensitive to sexual stimulation.

All four batches are implemented and accepted in game on the 2.4.1 release. The public 2.4.0 download does not include this feature.

The fluid-output dose change was accepted in-game on 2026-10-20 and included in the subsequent 2.4.3 release for 1.7. See the [implementation record](Docs/Development/Completed/欲望侵染体液产量与PNA剂量接入.md).

1. Select a current player-faction Master, open the Training tab, and enable **Bestow Bliss** in personal abilities. It starts off and requires no additional Master level, bond count or bridle.
2. Complete an ordinary paired encounter or Lovin with an eligible humanlike partner. The Master may occupy either role. Unbound partners and Sex Slaves bonded to another Master can receive effects; existing encounter permissions still apply.
3. In 2.4.3 on 1.7, each completion scales PNA load with the Master’s genital fluid output: effective total output is bounded to 7.5–250, with 20 giving +8 load points and a range of +3 to +100. It fills an existing legal PNA need, and adds up to 1 Corruption point. Existing addiction gains base +0.02, totaling +0.22 if input ends in the terminal stage. Initial addiction still requires full load.
4. Ordinary RJW encounters grant a shared 20% body-development budget when Body-part Training research is complete and actual participating parts are known. Native Lovin grants no part development.

Separate mood and opinion memories depend on pre-infestation current Corruption and current opinion of the actual source. Mood lasts one day with one global record. Opinion lasts three days with one record per Master, at most three Masters, fading over the final approximately 0.9 day. Repeated contact replaces and refreshes these memories.

Master recipients are immune. Training, rituals, self-training, personality excretion and solo acts do not trigger infestation. Disabling it stops future gains while old memories expire normally. The preference follows Personality Gel; clones do not inherit it, and PNA remains with the body. Infestation creates no bond or Chain advancement.

See [Bestow Bliss](PLAYER_GUIDE_EN.md#115-master-desire-infestation) for values, caps and persistence, or the [completion audit (Chinese)](Docs/Development/Completed/主人欲望侵染完成核对.md) for development and acceptance scope.

## 16. Other Effects on Bound Sex Slaves

A pawn with Sex Slave Chain:

- cannot join prison breaks;
- cannot join slave rebellions;
- has Berserk suppressed;
- permanently loses vanilla disabled-work and slave work-speed penalties once historical maximum Corruption exceeds zero;
- gains increasingly positive rape memories at high Corruption.

There are seven individual permissions: the original six initiation, reception and Training rules, plus separate self-training permission. Default consensual initiation is owner-only; Bus opens only its two reception rules. Actual owner initiation is immediately allowed by the unified policy. See the [2.3.1 notes](Docs/Releases/2.3.1/2.3.1发布说明.md).

At more than 0.1% Corruption, an SSC Sex Slave may share an ordinary multi-person bed with the bonded Master and active Assigned Trainer. For a vanilla slave, assign the Master or trainer first, then the slave. Vanilla lovers/spouses remain unaffected; medical rest and deathrest take priority.

After both pawns actually sleep together, the slave receives a one-day, non-stacking memory using the existing six mood values. Merely assigning a bed does not grant it. Vanilla and Mint lists show separate Master, Sex Slave and Trainer badges on the right of the name, with extra-permission status and threshold details on hover.

## 17. Special Apparel

**Legacy apparel.** SSC 2.5.5 removed both outfits below from crafting, trade, relics and random generation. Existing items retain their ordinary stats and wear restrictions. Their Corruption floors and decay modifiers have been removed. The recipes and Corruption effects below describe earlier versions.

### Apparel Bulletproof Suit

- inexpensive entry-level outfit;
- basic protection;
- holds Corruption at a minimum of 30%;
- unlocks that floor only after the pawn’s historical maximum Corruption has reached 30%;
- useful for maintaining a target that has already reached 30%;
- the floor only applies inside the current Chain-stage interval.

### Evilfall Combat Suit

- requires `Perfect Sex Slave`;
- strong armor and combat bonuses;
- holds Corruption at 100%;
- unlocks that floor only after the pawn’s historical maximum Corruption has reached 100%;
- forces denial of non-owner forced reception while bonded and restrictions are enabled;
- the floor only applies inside the current Chain-stage interval.

The legacy decay-multiplier direction does not match the item descriptions. Minimum-Corruption effects preserve only milestones the pawn has already reached inside the current Chain interval.

## 18. Important Settings

For a first game, keep defaults and review:

- `Allow direct Master selection` (off by default; enable it to bypass personal qualification for new choices);
- `Enable behavior restrictions`;
- `Enable specialization overrides`;
- Default behavior rules (separate window; batch overwrite requires confirmation);
- `Allow ritual enslavement`;
- `Enable Corruption decay`;
- `Base Corruption decay per day` (default 10% since 2.5.5, 2% in 2.5.4);
- The frozen 1.6 runtime retains `Enable Full Gelatinization Body Tint`; 2.4.2 on 1.7 uses the per-pawn switch on the Training tab instead;
- `Use Old Scoring`.

If a valid-looking target cannot be trained, try toggling `Use RJW original eligibility for training age checks`. The code branches behind this option are reversed relative to the displayed explanation.

### 18.1 Per-pawn gel appearance (2.4.2 / 1.7 only)

After full gelatinization, use Gel Appearance on the Training tab to enable per-pawn rendering, view the swatch/opacity and open the color wheel, RGB/HSV pages, HEX and opacity controls. Defaults are dark purple, 90% HSV saturation and 85% opacity. Resetting appearance does not change the rendering switch; cancel discards edits. Disabling rendering retains saved colors and gameplay effects. Vanilla eyes and FA animation/occlusion remain preserved. Missing per-pawn fields inherit the legacy global preference once. The pawn-gizmo color button was removed. The frozen 1.6 runtime keeps its original global body-tint behavior.

## 19. Compatibility

- `RJW Onahole`: preserves the Onahole receiver job during SSC scenes.
- `Rimworld Animations`: supports ritual animations and hides weapons during animation.
- `Human Cattle`: becomes the authoritative milk-reservoir system.
- `Equal Milking`: recognizes Permanent Lactation Phase when Human Cattle is absent.
- `RJW-PE`: reads age configuration for eligibility diagnostics.
- `Humanoid Alien Races`: Sex Reassignment Surgery uses allowed body types.
- `LifeForce`: conflicting SSC body states remove the LifeForce gene and drop it in a genepack.

### RimTalk and Scheduled Training

SSC's legacy RimTalk integration is suspended pending a complete redesign. SSC no longer sends scene dialogue, inserts Training interruption lines, clears RimTalk replies, or reserves dialogue generation. The settings page shows a suspension notice. RimTalk's own features remain controlled by RimTalk and its other extensions.

Scheduled Training remains part of SSC. Use each Sex Slave's Training tab to select a two-hour window and a frequency of once every 1–7 days. Automatic Training obeys both the timetable and the roughly nine-hour cooldown. Forced orders bypass the scheduled date/window, but not cooldown or safety checks.

<!-- Not-fully-implemented checklist temporarily hidden.
## 20. Content Not Fully Implemented

The following entries exist as research, defs, or placeholder code but do not currently form complete gameplay systems:

- Fine Training and sensitivity discovery;
- high-tier PNA weapon;
- automatic granting of `Erotic Word`;
- Genital Size Compatibility in the Binding Ritual.

Also note:

- Version 2.4.1 gates the launcher behind `Basic PNA Launcher`, retaining its research prerequisites; this was confirmed working in game;
- Complete Sex Reassignment Surgery (Male to Female) before scheduling the operation.
- Final Cow Specialization does not automatically grant Full Gelatinization Complete;
- Bus trade and daily Training rewards now share saved specialization progress;
- Bestow Bliss is implemented and accepted in all four batches in version 2.4.1; see the [completion audit](Docs/Development/Completed/主人欲望侵染完成核对.md). New Master active abilities and multi-trainer restructuring remain planned. The accepted PNA milestone is included in the 2.4.1 package.

-->

## 21. Quick Troubleshooting

### Why did no Seed of Desire quest appear?

The automatic quest is created on an eligible load only when Training is unfinished, no living non-Hollow player SSC Master exists, and the save has never successfully created its initial quest. An older save with a Master or completed research may therefore receive no automatic quest. Later quest/ruin rewards and the settings recovery buttons remain available; another unfinished claim quest prevents duplication.

### Why can an unqualified pawn still select Master?

`Allow direct Master selection` is off by default. When enabled, it permits the current identity choice without granting permanent qualification or research techprints. A Seed of Desire grants personal qualification. Disabling direct selection restricts new choices and preserves existing identities.

### Where are Master growth and damage sharing?

Select a Master and open the Training tab; see [Master growth and panel](#master-growth-and-panel-240). Experience is shown in the panel, while the health tab shows Symbiosis of Desire stages and bonuses. Damage sharing is configured in the same panel. It is disabled without a bridle; a temporary lack of eligible recipients does not prevent saving the preference.

### No Training option

Check:

- `Training` research;
- active trainer identity and the trainer's Training work assignment;
- target identity and `Allow Training`;
- the nine-hour cooldown;
- Assigned Trainer;
- Sex Slave Chain ownership;
- RJW target eligibility.

### Corruption reached a threshold but Chain did not advance

Push Corruption to the current Chain stage’s brake cap, then complete a Binding Ritual. The first Chain stage can reach 30%, but Chain severity advances only during ritual resolution. If Corruption is still being forced back to 10%, confirm that the latest DLL is loaded.

### Body-part experience does not increase

Complete `Body-part Training` and select an act mapped to the intended part.

### Cow cannot be selected

You need Milking Specialization research, `Sex Slave Chain` health stage 2 or higher (severity at least 30%), and Permanent Lactation Phase.

### Specialization reached 100% but did not upgrade

Perform Personality Excretion, edit the gel at a sculpting table, then implant it into a Hollow.

### Personality Excretion is ready but nobody performs it

The extraction job requires a manual right-click order.

### Full Gelatinization keeps failing

It remains risky until Corruption and all six body-part tracks reach 100%. Wait for the game to report guaranteed success.


<a id="22-244-culture-and-cosmetic-reshaping-17-development-only"></a>

## 22. 2.4.4 Culture and Cosmetic Reshaping (1.7 Only)

These additions are included in the 2.4.4 package for RimWorld 1.7.

### Culture and ritual development points

Choose **Master-slave Order** during ideology creation/reform to configure six precept groups: sex-slave attitudes, Training Officers, Masters, Master counts, bound-pawn counts and gender rules. Choices affect mood, opinion, leadership and count feedback. Cultural bond checks use actual Chains, not identity selection on the Training tab. Precepts neither grant Master qualification nor create bonds.

Ideology names, leader/moral-guide titles, ritual names and backgrounds have dedicated presets and dynamic text. Existing saved names remain. A title mentioning a chief does not create a separate role.

**Ritual development points** defaults to off in mod settings. Enable it to let SSC Binding Rituals award 0/0/1/2 points under vanilla fluid-ideology conditions and the reform cap. Disabling it keeps existing points and other rewards; past rituals are not backfilled.

### Starting cosmetic treatment

- **Surgery:** research PNA Cosmetic Application (1,500 points; Basic PNA Application + Sterile Materials). Use an eligible Medical 8 doctor and **10 normal PNA + 3 industrial/glitterworld medicine**. Adult colonists, colony slaves and prisoners must pass individual eligibility checks.
- **Ritual:** Master-slave Order provides a Reshaping Ritual without research. Pick a distinct practitioner and recipient of that ideology; the practitioner needs Medical 6. Supply **20 normal PNA + 2 herbal medicine**. Eligible adult colonists/colony slaves can receive treatment; prisoners use surgery. Spectators are optional and may follow other ideologies. Let the practitioner bring materials before the 5,000-tick main stage.
- Each success improves vanilla Beauty by one step, capped at +2. Recovery causes pain and work penalties, stronger after failure; health details show the time remaining. Wait for recovery before repeating. Gene-sourced, suppressed, conflicting or ambiguous Beauty states are rejected; modded levels above +2 remain untouched.

2.4.4 also fixes Personality Excretion aborting on an empty fixed-interaction resolution; existing work and extraction requirements remain.

See [full guide section 25](PLAYER_GUIDE_EN.md#25-244-culture-rituals-and-cosmetic-reshaping-17-development-only) and [version verification](Docs/Releases/2.4.4/2.4.4版本验证.md) for rules and release status.

## 23. 2.4.5 body development and maintenance (1.7, unreleased)

Research PNA internal modification, then use normal medical bills to start uterine or stomach development. Each surgery requires five concentrated PNA, six medicines and Medicine 10. Medicine-category filtering still respects patient medical-care settings. Successful surgery starts independent body progress at 1%.

Uterine development blocks new conception until completion; the body-management fertility toggle then starts off. Enabling it gives ×2.5 vanilla fertility and ×0.8 duration for eligible new pregnancies. It cannot be disabled during pregnancy. Stomach development provides staged hunger/eating-speed benefits and vanilla normal-ingestion food-poisoning immunity only at 100%.

Other changes add native Master PNA addiction immunity, update cat/dog ability copy and icons, and fix stalled consecutive Personality Excretion jobs. Core features have batch acceptance; later body-resource deployment/display acceptance is also closed. These additions are included in the 2.4.6 package; the old v2.4.4 package excludes them. See the [2.4.5 scope](Docs/Releases/2.4.5/2.4.5发布说明.md#english).


<a id="24-246-personal-abilities-and-romance-controls-17-unreleased"></a>

## 24. 2.4.6 personal abilities and romance controls (1.7)

The Training tab separates behavior restrictions from romance controls. Chain stage 2 unlocks initiative preferences for courtship, proposals and ending relationships plus partner selection; stage 3 unlocks response preferences and acceptance guarantees; stage 4 enables one-time named commands. Tooltips show the actual localized Chain-stage name. Losing a stage suspends its controls without erasing saved choices.

Initiation requires both the behavior and the partner category to be allowed. Select any combination of the actual Master, SSC sex slaves and other pawns. Breakup/divorce reads its behavior preference without the partner filter. Ordinary acceptance defaults on; all three acceptance guarantees default off. A guarantee controls only its owner's response and cannot override the other pawn's initiation restriction or necessary interaction conditions.

A named command runs once for a currently eligible target; interruption ends it. Real interactions determine results, mood, logs and history. Clicking a setting does not grant an event memory. Each control panel has its own personal reset: restore that pawn's preferences without changing global templates, relationships or memories. Ordinary personality transfer carries romance preferences/history; a new clone gets default control preferences.

Bestow Bliss, damage sharing, milk production, fertility and gel rendering use shared personal-control interfaces while retaining their individual requirements, defaults and save owners. Being displayed together does not make all five personality data.

PNA item/research descriptions explain existing production: complete genital Training, provide nutrition, accumulate 20% base progress per day and produce ten units at full progress. Output goes nearby on a map or into caravan inventory. Concentration research unlocks drug-lab recipes (5→1 or 20→4) and campfire/stove recipes (10→1); research alone does not grant bodily production. Rabbit clones are not an available route.

Simplified Chinese copy has in-game acceptance; the other three languages have review approval but await deployment/in-game display. Final PNA guidance was deployed and accepted as effective on 2026-10-27. The public v2.4.6 package includes 2.4.5 and these additions. See [2.4.6 scope](Docs/Releases/2.4.6/2.4.6发布说明.md#english) and [verification](Docs/Releases/2.4.6/2.4.6版本验证.md).

<a id="ssc-247"></a>
## 25. 2.4.7 sensitivity, production controls and compatibility (1.7)

**Version 2.4.7, 2026-10-28.** This section covers the new release content; the earlier public v2.4.6 package does not contain these additions. See the [development notes](Docs/Releases/2.4.7/2.4.7发布说明.md#english).

- **Sensitivity:** select it in the Training tab's body panel; off by default. Eligible player-faction SSC slaves unlock one level per Chain stage. The button shows the saved choice, the indented line shows the effective level, and locked options explain why in tooltips. Levels provide ×2/×4/×8/×16 frequency factors, increased vulnerability and stage-dependent ongoing mood. A stage reduction limits the effect without overwriting the choice; the choice belongs to the body.
- **General frequency stat:** defaults to ×1. SSC levels contribute one factor; valid external sources can also affect RJW pawns without SSC identity. It does not automatically accelerate everyone. Automatic warm-up, fatigue slowdown and a standalone framework are not included.
- **Personal PNA production:** an existing ordinary producer can be paused/resumed in the body panel; enabled by default. Pausing preserves batch progress and stops natural accumulation, the relevant maturation contribution, extra production nutrition cost and full-batch settlement. Resuming does not catch up. The percentage is progress toward the next batch, not item inventory; disabled and insufficient-nutrition markers are distinct and shared with the health page.
- **Master bonds:** eligible adult slaves receive a voluntary base-attraction floor of 1 toward their actual Master, with corresponding local willingness handling. Master-side willingness, body conditions and task permissions remain required; an interaction is not guaranteed.
- **Manual UAP groups:** with matching UAP installed, manual groups can start while SSC restrictions remain enabled and obey personal rules. A separate manual permission override defaults to off and only applies to that explicit window request. Other matching/body conditions remain; unfinished sessions are canceled on load, not resumed.
- **Training and resonance:** an already-started SSC receiver becoming downed can continue Training/Binding Rituals. Trainer downing, death and cancellation retain their original rules. Resonance queries avoid repeated statistics while preserving values and refresh behavior.

Behavior restrictions now sit directly below identity controls. Scoped in-game acceptance and the full release gate are separate; see [validation boundaries](Docs/Releases/2.4.7/2.4.7版本验证.md).

<a id="ssc-248"></a>
## 26. 2.4.8 Broodmother, imprints and management (1.7)

**Version 2.4.8, 2026-10-31.** These additions are included in 2.4.8 and were not in the earlier public v2.4.7 package. See the [development notes](Docs/Releases/2.4.8/2.4.8发布说明.md#english).

- **Seventh specialization: Broodmother.** New selection/reselection requires Chain stage 3 and completed uterine development. Eligible Training, teaching, playing and live births advance development, unlocking staged benefits and Beauty; Gel processing provides the final form. Lower stages alone do not newly suspend existing achievements; other current eligibility still applies.
- **Preconception presets:** sex, species source and the initial-imprint preset unlock at 20%, 50% and ordinary completion. Settings belong to the uterine body, can be prepared with fertility off, and cannot change during pregnancy/labor. They apply only on actual generation, not to existing offspring, genes or litter size.
- **Conception:** the final form selects an eligible non-hostile adult humanlike or animal target on the same map, approaches and completes a shared scene before committing pregnancy to the caster. Success starts a seven-day cooldown; interruption grants neither conception nor success cooldown. Pregnancy retains but disables the ability; unfinished scenes are canceled on load.
- **Personality imprints:** Seed routing, first-new-binding differentiation, role locks and stat effects follow each form's rules. Imprints follow personality transfer; the initial form itself grants no SSC role/Chain. Current Masters cannot undergo personality extraction; old gels retain existing compatibility.
- **Frequency sources:** five PNA factors span ×1.10 to ×2; five completed body paths add a combined +0.50 offset. These compose with sensitivity and imprint factors; disabling personal sensitivity leaves other valid sources active.
- **Hollow needs:** the completed state disables Joy, Comfort, Beauty, Outdoors, Indoors and RoomSize. Other needs/effects remain.
- **Trainer convenience:** assign-and-enable, or enable the current assignee in place. New enabling uses priority 3 and preserves existing enabled priorities. Closing work keeps the assignment without automatic re-enabling. The entire work category is enabled, including eligible personality extraction/implantation tasks.

Scoped feature, localization, Beauty and color acceptance is recorded separately from a full release gate. At the 2.4.8 release, replicas, room effects and framework integration were future work; the emitter devices are now covered by the 2.4.9 section; see [validation](Docs/Releases/2.4.8/2.4.8版本验证.md).


<a id="ssc-249"></a>
## 27. 2.4.9 emitters and PNA maintenance (1.7)

### Choose an emitter for your technology level

After PNA Simple Application, the incense research opens a three-tier device line:

| Device | Main choice | Running conditions |
| --- | --- | --- |
| Aphrodisiac censer | Non-electric, fixed radius 5 | Refill humpshrooms; runs while fueled, no switch |
| Electric aphrodisiac atomizer | Adjustable radius 5–10 | Electricity and humpshrooms; direct player switch |
| Aphrodisiac emitter | Spacer, radius 5–20, no running refills | Electricity only; direct player switch |

Targets must be within the radius and in the same room. Devices accumulate RJW's humpshroom effect rather than supplying PNA load. Stages follow the final loaded Def in your mod environment. The lower tiers are built empty and use vanilla refueling work. Switching off or losing fuel/power stops new exposure; existing effects decay normally. All three have dedicated art and four-language descriptions.

### Choose a personal PNA target stage

Find **PNA maintenance stage** in an eligible bound slave's Training tab, change the default Off to one of five stages, and supply ordinary PNA.

- On maps, own inventory comes first, then reachable, allowed and reservable map supplies. One dose is attempted after the current task and before ordinary work, without interrupting eating, sleeping, Training, work, forced orders or queued jobs.
- Caravans use personal inventory, then shared stock including pack animals. Maintenance works during travel/daytime stops and pauses at night rest; the Master need not travel. Vanilla drug policy runs first, then at most one extra dose is taken if still below target.
- Reaching the target stops replenishment. Stage 1 replenishes after activation disappears. One dose can overshoot; missing supplies fall back to ordinary work, and concentrate is not substituted.
- The setting belongs to the current Chain: save/load preserves it, removal/replacement loses it, and a new Chain starts Off. Turning it off neither disables vanilla drug policies nor stops PNA production.

Conception now has a dedicated bud icon; ability eligibility and cooldown are unchanged. Devices/art, map/caravan maintenance and the icon have scoped in-game acceptance; the actual formal gate and upload receipts are recorded separately. See [full rules](PLAYER_GUIDE_EN.md#ssc-249) and [2.4.9 notes](Docs/Releases/2.4.9/2.4.9发布说明.md#english).

<a id="ssc-249-gel"></a>
### Depravity Gel (2.4.9 supplement)

> This section documents 2.4.9. For the shared hypnosis effect, crystal crafting and current scene rewards, see [2.5.5](PLAYER_GUIDE_EN.md#ssc-255).

An ingestible item separate from Personality Gel used for personality transfer. Eligible SSC slaves with completed anal development and the required present organ can enable **Depravity Gel production** under body management; it defaults to Off.

- Base production is one unit per two days, faster at higher Chain stages, with map/caravan delivery. Off keeps progress; a full batch or failed delivery does not discard stock.
- While accumulating, work speed×0.90 and natural Corruption decay×2 apply. Missing location, lost eligibility or a full batch pauses these costs. The pawn's first eligible real orgasm per scene adds 0.10 of a batch; a full batch still consumes the opportunity.
- One dose gives one layer for one day: mood+20, work speed×0.95. Redosing refreshes duration. Masters are immune; ordinary humanlikes can receive the effect.
- Each real orgasm by the recipient adds two extra Corruption percentage points, up to ten extra gel points per scene, within existing stage caps. It does not bind or advance stages. Redosing, driver replacement and loading do not refresh the same Job's budget.

Functionality, dedicated art and concise four-language text have scoped acceptance. Values are development settings open to balance. See [full rules](PLAYER_GUIDE_EN.md#ssc-249-gel) and the [completion record](Docs/Development/Completed/堕落凝胶/堕落凝胶四步开发完成核对.md).
