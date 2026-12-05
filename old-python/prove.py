"""Solve Farkle exactly, test the simple rules against the optimum, and confirm with real dice.

    python prove.py                  full run, house rule: a turn under 500 can't be banked
    python prove.py --min-bank 0     no minimum
    python prove.py --quick          fewer simulated turns/games
"""
import argparse
import time

from farkle.scoring import CLASSIC, STANDARD
from farkle.sim import head_to_head, turn_stats
from farkle.solver import Solver, evaluate
from farkle.strategies import INF, Optimal, Rules, bank_when_dice_left, simple_rules

CAP = 30000

ap = argparse.ArgumentParser()
ap.add_argument("--quick", action="store_true")
ap.add_argument("--min-bank", type=int, default=500, help="smallest turn total you may bank (default 500)")
args = ap.parse_args()
MIN = args.min_bank
SIMPLE = simple_rules(MIN)
TURNS = 50_000 if args.quick else 400_000
GAMES = 4_000 if args.quick else 40_000


def exact(strategy, rules=STANDARD):
    return evaluate(strategy, rules, cap=CAP, min_bank=MIN)[0][6]


def section(title):
    print(f"\n=== {title} " + "=" * (70 - len(title)))


def flat(points):
    return {n: points for n in range(1, 7)}


start = time.time()
print(f"House rule: a turn worth less than {MIN} can't be banked." if MIN else "No minimum to bank.")
solver = Solver(STANDARD, cap=CAP, min_bank=MIN)
OPT = Optimal(solver)
best = solver.turn_ev()

section("1. Optimal single-turn play (exact dynamic programming)")
print(f"Expected points per turn, playing perfectly: {best:.2f}")
print(f"(cap check: solving with cap 50,000 gives {Solver(STANDARD, cap=50000, min_bank=MIN).turn_ev():.4f})")
print("\nBank as soon as your turn total reaches:")
for n in range(1, 7):
    first = next((t for t in range(50, CAP, 50) if solver.should_bank(t, n)), None)
    print(f"  {n} dice left to roll: {first:>6}")

section("2. Simple rules vs optimal (exact expected points per turn)")
baselines = [
    SIMPLE,
    Rules("ablation: simple banking, but keep every scoring die", bank_at=SIMPLE.bank_at),
    Rules("ablation: simple keeping, but always bank at 500", bank_at=flat(500), throwback_dice=5,
          throwback_under=350, throwback_turn={6: INF, 5: 500}, first_roll_under=SIMPLE.first_roll_under),
    Rules("ablation: rule 2 off (6-dice throwback only)",
          bank_at=SIMPLE.bank_at, throwback_dice=6, throwback_under=350, throwback_turn=INF,
          first_roll_under=SIMPLE.first_roll_under),
    Rules("ablation: rule 2 without the 500 limit",
          bank_at=SIMPLE.bank_at, throwback_dice=5, throwback_under=350, throwback_turn=INF,
          first_roll_under=SIMPLE.first_roll_under),
    Rules("folk: keep everything, bank at 300", bank_at=flat(300)),
    Rules("folk: keep everything, bank at 500", bank_at=flat(500)),
    Rules("folk: keep everything, bank at 1000", bank_at=flat(1000)),
    bank_when_dice_left("folk: keep everything, bank at 1000 or with < 3 dice", 1000, 3),
]
if MIN >= 300:
    del baselines[5]  # "bank at 300" plays the same as "bank at 500" under this minimum
evs = {}
print(f"  {'strategy':58s} {'pts/turn':>9s} {'vs optimal':>11s}")
print(f"  {OPT.name:58s} {best:9.2f} {0:11.2f}")
for b in baselines:
    evs[b.name] = exact(b)
    print(f"  {b.name:58s} {evs[b.name]:9.2f} {evs[b.name] - best:+11.2f}")

section(f"3. Real dice: {TURNS:,} simulated turns per strategy")
print(f"  {'strategy':58s} {'simulated':>9s} {'+/- 2se':>8s} {'exact':>8s}")
folk = next(b for b in baselines if b.name.startswith("folk"))
for strat, ex in ((OPT, best), (SIMPLE, evs[SIMPLE.name]), (folk, evs[folk.name])):
    mean, se = turn_stats(strat, TURNS, seed=11, min_bank=MIN)
    flag = "" if abs(mean - ex) < 3 * se else "   <-- MISMATCH"
    print(f"  {strat.name:58s} {mean:9.2f} {2 * se:8.2f} {ex:8.2f}{flag}")
print("  (all three strategies roll from the same random stream, so they tend to drift together)")

section(f"4. Head-to-head games to 10,000 ({GAMES:,} games each, seats alternate)")
for a, b in ((SIMPLE, OPT), (OPT, folk), (SIMPLE, folk)):
    p, se = head_to_head(a, b, GAMES, seed=7, min_bank=MIN)
    print(f"  {a.name:18s} beats {b.name:38s} {100 * p:5.1f}%  (+/- {200 * se:.1f})")

section("5. Same simple rules under the older 'classic' scoring (doubling, straight 1000)")
classic_best = Solver(CLASSIC, cap=CAP, min_bank=MIN).turn_ev()
classic_simple = exact(SIMPLE, CLASSIC)
print(f"  optimal {classic_best:.2f}   simple rules {classic_simple:.2f}   ({classic_simple - classic_best:+.2f})")

print(f"\nDone in {time.time() - start:.0f}s")
