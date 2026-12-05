# FarkleSim 🎲

**Finds the best way to play Farkle, proves it with exact math and millions of simulated games, and boils it down to four rules you can remember.**
The results come from dynamic programming (exact) and are checked by rolling simulated dice.
The four rules score 577.8 points a turn against 580.9 for perfect play.
[`guide.html`](guide.html) is the strategy guide: the rules and the odds tables on one page (download it and open it in a browser).

![The Farkle strategy guide](docs/screenshot.png)

## Rules modelled

The common modern scoring (most boxed sets):

| Combination | Points |
|---|---:|
| Single 1 / single 5 | 100 / 50 |
| Three 1s / three of N | 1000 / N×100 |
| Four / five / six of a kind | 1000 / 2000 / 3000 |
| 1-2-3-4-5-6 straight | 1500 |
| Three pairs (incl. four of a kind + a pair) | 1500 |
| Two triplets | 2500 |

Combinations must come from a single roll. If all six dice score, you get hot dice and may roll all six again.
A Farkle (no scoring dice) loses the turn's points. House rule: a turn worth less than 500 can't be banked
(`--min-bank` changes it).

`Game.cs` also has the older "classic" scoring (four of a kind = double three of a kind, straight 1000).
The same 4 rules lose only 2.3 points a turn there (2.4 with no minimum).

Games are to 10,000 (two players exactly; 2–5 players simulated). When someone reaches 10,000, everyone else gets one last turn to beat the top score.

## Results

### The cheat sheet (house rule: you can't bank a turn under 500)

**What to keep**

1. **Six dice in hand** (start of turn, or hot dice): if your scoring dice add up to **less than 350**
   (**less than 500 on the first roll of the turn**), keep just **one** (a 1 if you have one, otherwise a 5)
   and reroll the other five.
2. **Five dice in hand:** do the same, but only while your turn total is **under 500**.
3. **Any other time:** keep every scoring die.

**When to bank** (count the dice you would roll next)

4. **1–3 dice: bank at 500. 4 dice: bank at 1050. 5 dice: bank at 3100. 6 dice: always roll.**

   These are the solver's exact break-even points, not rounded guesses (see "Why these banking numbers" below).

   **The score doesn't change any of this**, even near 10,000 and with 2–5 players: when a bank reaches 10,000,
   take it. Banking 5 dice anywhere from 2,500 up is fine too. See "Score-related recommendations" below.

Examples: `1 5 5 2 3 6` on six dice is worth 200, so keep the 1 and roll five.
`1 2 2 2 4 6` is worth 300, so keep the 1 and roll five (three 2s aren't worth breaking up five dice for).
On the first roll, `1 3 3 3 4 6` (400) and `3 3 3 5 2 6` (350) are under 500 too, so keep just the 1 or the 5.
Later in the turn (after hot dice), `4 4 4 2 3 6` is worth 400, so keep the 4s.
If you roll `3 3 3` with no 1 or 5, you have to keep the 3s.

The first-roll line is 500 because, with the 500 minimum, a 350–450 opening can't be banked anyway.

**How often a turn scores nothing** (exact, `reach` mode): playing the 4 rules, **45%** of turns end in a Farkle
before you can bank 500. Even playing only to reach 500, at least 43% of turns can't. Keeping everything and
banking at 500 Farkles 49% of the time.

### How good is it?

Average points per turn, with the 500 minimum (exact, from `prove`):

| Strategy | Points / turn | vs. perfect |
|---|---:|---:|
| Perfect play (solver) | **580.9** | — |
| **The 4 rules above** | **577.8** | **−3.1 (0.5%)** |
| Rules for banking, but always keep every scoring die | 525.8 | −55.1 |
| Rules for keeping, but always bank at 500 | 490.7 | −90.2 |
| Keep everything, bank at 1000 or with < 3 dice left | 477.8 | −103.1 |
| Keep everything, bank at 500 | 450.1 | −130.8 |
| Keep everything, bank at 1000 | 400.1 | −180.8 |

Over 40,000 games to 10,000 points, the 4 rules beat perfect play **49.7%** of the time (±0.5).
Both win about **73%** of games against "keep everything, bank at 500".
400,000 turns of simulated dice match the exact numbers.

The biggest single lesson is **rule 1**. Most people keep every 1 and 5 they roll; throwing
them back to reroll more dice is worth about 55 points a turn.

### What perfect play actually does

The solver's exact banking points:

| Dice left to roll | 1 | 2 | 3 | 4 | 5 | 6 |
|---|---:|---:|---:|---:|---:|---:|
| Bank at (500 minimum) | 500 | 500 | 500 | 1050 | 3100 | 18400 |
| Bank at (no minimum) | 350 | 300 | 450 | 1050 | 3100 | 18400 |

When perfect play keeps fewer than all its scoring dice, it nearly always keeps exactly one die (a 1 before a 5).
It never splits up a triple of 4s or higher. With 4 or fewer dice it almost always keeps everything.

### Why these banking numbers

The bank point is where banking and rolling on are worth the same. The solver gives the exact value of rolling on
(playing perfectly afterwards), so it can find that point. With 4 dice and the 500 minimum:

| Turn total | 950 | 1000 | **1050** | 1100 |
|---|---:|---:|---:|---:|
| Value of rolling on | 962.3 | 1004.3 | 1046.3 | 1088.3 |
| Better to | roll (+12) | roll (+4) | **bank (+4)** | bank (+12) |

With 5 dice, rolling on wins up to 3050 (+1.9) and banking wins from 3100 (+2.0).
Because the two choices are nearly equal close to the bank point, a table that is a little off costs only a fraction
of a point per turn: 500 / 1050 / 3100 makes 577.78; ChatGPT's 950 / 2750 makes 577.76.

### With no minimum

The same keep rules work, minus the first-roll part (it costs 0.9 points a turn without a minimum).
For banking, use **1–2 dice: 300, 3 dice: 500, 4 dice: 1050, 5 dice: 3100**.
Perfect play makes 601.6 points a turn and the rules make 598.4 (−3.1). Run `prove --min-bank 0`
(output in `results/prove_min0_log.txt`).

### Compared with ChatGPT's advice

Scored exactly by `compare` (points per turn, no minimum / 500 minimum):

| Strategy | No min | 500 min |
|---|---:|---:|
| Perfect play | 601.6 | 580.9 |
| Our 4 rules | 598.4 | 577.8 |
| ChatGPT's banking + ChatGPT's keep advice | 591.8 | 566.4 |
| ChatGPT's banking + our keep rules | 598.4 | 577.8 |

- **Banking:** ChatGPT's 4-dice and 5-dice numbers (950, 2750) are too low: at those totals rolling is worth
  12 and 25 points more than banking. It still loses almost nothing overall, because being a little off near
  break-even costs little, and those spots are rare.
- **Keeping:** its advice to keep only one 1 instead of 1+5, one 5 instead of two 5s, and one 1 instead of two 1s is right.
  Where it goes wrong is **"keep the triple"** of 2s or 3s instead of a single 1 or 5.
  At the start of a turn, `1 2 2 2 4 6` is worth 372 if you keep just the 1, but 256 if you keep the 1 with the 2s
  and 243 if you keep the 2s alone (500 minimum). It also says to throw back the 5 from `1 1 1 5`,
  but with 1000 in hand you bank, so keep the 5 (1050 vs 1000).
- **Being ahead or behind near 10,000:** it matters for your *chances*, but not for how to *play* (see the score table below).

### Score-related recommendations (2–5 players)

**Short version: the score changes your chances, not your play.** Keep using the 4 rules at every score.
Every score-based change tested below either loses games or makes no measurable difference.

How these were measured: one player follows the change while everyone else plays the 4 rules, over 400,000
games per cell. Each game is replayed with the same dice and that player on the plain 4 rules, so the
difference is measured directly (the error is ±0.01–0.07 points). When someone reaches 10,000, everyone else
gets one last turn and must pass the top score. Numbers are win-% points versus the 4 rules (`mp` mode).

| Situation | What to do | Win-% points lost by doing otherwise (2 / 3 / 4 / 5 players) |
|---|---|---|
| A bank would take you to 10,000 or more | **Bank as the 4 rules say.** Don't hold out for a cushion. | Hold out for 10,250+: −1.3 / −1.1 / −0.9 / −0.8 · 10,500+: −3.1 / −2.5 / −2.1 / −1.8 · 11,000+: −8.2 / −6.3 / −5.1 / −4.2 |
| You're ahead and 8,000+ | **Play the 4 rules.** | Banking with 4 dice at 500: −0.02 / −0.02 / −0.01 / −0.01 (nothing) |
| Someone else is at 8,000+ and ahead of you | **Play the 4 rules.** Don't press to catch up. | Won't bank with 1–4 dice until you've made up half the gap: −0.7 / −0.8 / −0.7 / −0.6 · the whole gap: −2.7 / −2.7 / −2.4 / −2.2 |
| Same, but they're at 9,000+ | **Play the 4 rules.** | Half the gap: −0.3 / −0.3 / −0.2 / −0.2 · the whole gap: −1.3 / −1.3 / −1.1 / −1.0 |
| Someone has reached 10,000 (your last turn) | Keep rolling until you pass the top score. | (forced: anything less loses) |

With more players, every mistake costs a little less, because you win less often to begin with.
Your fair share is 50 / 33.3 / 25 / 20%.

**Take the money with 5 or 6 dice?** Rule 4 says to bank 5 dice at 3,100 and always roll 6.
This table shows what banking earlier costs (`bankat` mode):

| Bank at | Points per turn | 2 players | 3 players | 4 players | 5 players |
|---|---|---|---|---|---|
| 4 rules (5 dice at 3,100, 6 dice never) | 577.8 | 49.96% | 33.35% | 24.89% | 19.91% |
| 5 dice at 3,000 | 577.8 | −0.01 | −0.01 | −0.01 | +0.01 |
| 5 dice at 2,500 | 577.6 | 0.00 | −0.07 | −0.04 | −0.06 |
| 5 dice at 2,000 | 577.1 | −0.07 | −0.15 | −0.17 | −0.18 |
| 5 dice at 1,500 | 572.8 | −0.8 | −1.0 | −1.0 | −0.9 |
| 5 or 6 dice at 3,000 | 575.4 | −0.25 | −0.37 | −0.34 | −0.40 |
| 5 or 6 dice at 2,500 | 572.4 | −0.6 | −0.8 | −0.8 | −0.9 |
| 5 or 6 dice at 2,000 | 569.2 | −1.1 | −1.4 | −1.4 | −1.5 |
| 5 or 6 dice at 1,500 | 541.3 | −5.9 | −6.6 | −6.2 | −5.8 |

So banking **5 dice at 2,500 or more costs nothing you'd notice**; take the money. Banking with **hot dice
(6) does cost** something. Rolling six dice is almost free: you Farkle only 2.3% of the time.

**Two players, solved exactly.** The `endgame` mode works out the best play to *win* for every pair of
scores, not just the most points per turn. It beats the best score-blind play only 50.23% to 49.77%, and the
4 rules 50.73% to 49.27%. No single turn is worth more than 0.65 win-% points; the biggest spots are when
both players are near 9,500. The simulation above agrees: for "bank 1–4 dice at the minimum once you lead at
7,000+", the exact answer is 48.685% and the simulation gives 48.80% ± 0.04. The small gap comes from
last-turn keeps: the exact solver plays them perfectly, the simulation keeps the usual way. Going first is
worth 52.8% to 47.2%. Your *chances* do swing a lot with the score:

| You \ opponent | 2,000 | 3,000 | 8,500 | 9,000 | 9,500 | 9,900 |
|---|---|---|---|---|---|---|
| 2,000 | 53 | 42 | 1 | 1 | 0 | 0 |
| 9,000 | 100 | 99 | 67 | 57 | 44 | 35 |

(Win % at the start of your turn, two players who both play to win.)

## Why "perfect play" is really perfect

"Perfect" here means: the most points you can expect to bank **this turn**, under these scoring rules.
It is not "most likely to win the game" (see the next section). For that goal it is proven, not estimated:

- **Everything that matters fits in two numbers.** The dice have no memory, so the only things that affect
  the rest of your turn are the points you have this turn and how many dice you roll next.
- **Every option at every spot is checked.** For each turn total and dice count, the solver goes through every
  roll (with its exact probability) and every legal way to keep dice from it, and takes the best choice.
  This is dynamic programming (the Bellman equation): it gives the exact best average, not a guess.
- **There is nothing to loop on.** Every keep adds at least 50 points, so each spot only leads to spots with
  a higher turn total. Working down from the top, each value depends only on values already worked out.

It rests on four things, each checked:

| Assumption | How it's checked |
|---|---|
| Above 30,000 in one turn, you bank | Solving with a 50,000 limit gives the same answer to 4 decimals |
| For each number of dice kept, only the highest-scoring keep matters | Holds because more points never hurt; the `test` mode checks every state |
| The scoring code is right | Tests check combinations and the known chance of a Farkle for 1–6 dice (2/3, 4/9, … 2.31%) |
| The math matches real dice | 400,000 simulated turns land within random error of the exact values |

Every other strategy, scored with the same exact method, comes out lower, which it must if the solver is right.

## What "optimal" means here

The solver maximizes the **expected points per turn**. That is the right goal for most of a game,
and the `endgame` mode shows that playing to *win* instead changes almost nothing (above).
Not modelled: penalties for three Farkles in a row; more than two players in the exact endgame (2–5 players are simulated).

## Running

C# / .NET 10, same layout as FlipSevenSim. Every mode takes `--min-bank N` (default 500; `--min-bank 0` = no minimum).
```
dotnet build -c Release
dotnet bin/Release/net10.0/FarkleSim.dll bench                 # timings
dotnet bin/Release/net10.0/FarkleSim.dll test                  # checks below
dotnet bin/Release/net10.0/FarkleSim.dll prove                 # solve + compare + sim + h2h, the tables above
dotnet bin/Release/net10.0/FarkleSim.dll solve                 # results/solve_min500.csv   optimal value, bank points
dotnet bin/Release/net10.0/FarkleSim.dll compare               # results/compare_min500.csv exact table, ChatGPT, classic
dotnet bin/Release/net10.0/FarkleSim.dll sim [turns]           # results/sim_min500.csv     real dice vs exact
dotnet bin/Release/net10.0/FarkleSim.dll h2h [games]           # results/h2h_min500.csv     games to 10,000
dotnet bin/Release/net10.0/FarkleSim.dll diff                  # results/diff_min500.csv    where the rules lose points
dotnet bin/Release/net10.0/FarkleSim.dll keeps                 # results/keeps_min500.csv   where perfect play keeps less
dotnet bin/Release/net10.0/FarkleSim.dll endgame               # results/endgame_min500.csv win-chance bank points by score
dotnet bin/Release/net10.0/FarkleSim.dll endrules              # tries score-based rules on top of the simple rules
dotnet bin/Release/net10.0/FarkleSim.dll endgain               # win-% gained per turn by knowing the score
dotnet bin/Release/net10.0/FarkleSim.dll mp [games]            # results/mp_min500.csv      score rules, 2-5 players
dotnet bin/Release/net10.0/FarkleSim.dll bankat [games]        # results/bankat_min500.csv  take the money with 5-6 dice
dotnet bin/Release/net10.0/FarkleSim.dll reach                 # how often a turn banks nothing
```
Each mode also writes its console output to `results/<mode>_min<N>_log.txt`.
Run times: the exact solve takes 0.01 s; the full `prove` (400k turns and 40k games per strategy) takes
about 1.5 s on all cores. The endgame modes solve 40,000 score pairs (1.5–2.5 min); `endgame` then scores
exact matches against the score-aware player (about 10 min in all). `mp` and `bankat` at 400,000 games
take 3–5 min each on one core (faster on all cores). CPU only, under 1 GB of memory.

| File | What it does |
|---|---|
| `Game.cs` | Scoring, every legal keep, strategies (simple rules, folk, ChatGPT), xoshiro RNG, dice simulation |
| `Solver.cs` | Exact solver (backward induction over turn total × dice left), and exact scoring of any strategy |
| `guide.html` | Strategy guide: the 4 rules plus the odds tables (open it in a browser) |
| `Multi.cs` | Games for 2–5 players, score-based rule changes, paired comparison |
| `Endgame.cs` | Exact two-player win-chance solver, exact match scoring, score-based rule family |
| `Program.cs` | The modes above |

The first version was Python; it gave the same numbers and is kept in `old-python/` for reference.

## Contributing

This is a personal tool, published as-is, and doesn't take issues or pull requests. Fork it and make it your own. 🎲

## License

MIT — see [LICENSE](LICENSE). © 2026 RelentlessOldMan.
