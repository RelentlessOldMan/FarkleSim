"""Score the strategy ChatGPT suggested, exactly, against perfect play and our simple rules.

ChatGPT's advice (paraphrased):
  Bank at: 5 dice 2750, 4 dice 950, 3 dice 400, 2 dice 250, 1 die 300; 6 dice almost never.
  "When continuing, keep the fewest dice necessary to secure a valuable score, unless you can get hot dice."
  1+5 -> keep the 1; two 5s -> one 5; two 1s -> one 1; 1+5+5 -> the 1; three 2s -> keep the triple;
  three 1s + a 5 -> keep the triple, reroll the 5. If banking, or keeping everything gives hot dice, keep everything.
  With a 500-per-turn minimum: bank at max(500, the above).
"""
from farkle.scoring import STANDARD, fmt, full_score
from farkle.solver import Solver, evaluate
from farkle.strategies import SIMPLE, Rules, simple_rules

CAP = 30000
GPT_BANK = {1: 300, 2: 250, 3: 400, 4: 950, 5: 2750, 6: None}


class ChatGPT(Rules):
    """ChatGPT's keep advice, applied at every dice count."""

    def keep(self, t, n, roll, opts):
        everything = opts[-1]
        if everything[0] == n or self.bank(t + everything[1], n - everything[0]):
            return everything  # hot dice, or banking anyway: take it all
        kinds = [f for f in range(6) if roll[f] >= 3]
        if kinds:  # keep the biggest n-of-a-kind alone, reroll any loose 1s/5s
            f = max(kinds, key=lambda f: full_score(STANDARD, tuple(roll[g] if g == f else 0 for g in range(6))))
            kc = tuple(roll[g] if g == f else 0 for g in range(6))
            return (sum(kc), full_score(STANDARD, kc), kc)
        return next(o for o in opts if o[0] == 1)  # only loose 1s/5s: keep one (a 1 first)


def ev(strategy, min_bank=0):
    return evaluate(strategy, STANDARD, cap=CAP, min_bank=min_bank)[0][6]


def show(rows, best):
    for name, v in rows:
        print(f"  {name:55s} {v:8.2f} {v - best:+8.2f}")


if __name__ == "__main__":
    for min_bank in (0, 500):
        s = Solver(STANDARD, cap=CAP, min_bank=min_bank)
        best = s.turn_ev()
        ours = simple_rules(min_bank)
        print(f"\n=== {'no minimum' if not min_bank else 'must have 500 to bank (every turn)'} ===")
        print(f"  {'strategy':55s} {'pts/turn':>8s} {'vs best':>8s}")
        show([
            ("perfect play", best),
            ("our 4 simple rules", ev(ours, min_bank)),
            ("ChatGPT (its banking + its keep advice)", ev(ChatGPT("gpt", GPT_BANK), min_bank)),
            ("ChatGPT banking numbers + our keep rules",
             ev(Rules("x", GPT_BANK, ours.throwback_dice, ours.throwback_under, ours.throwback_turn,
                       ours.first_roll_under), min_bank)),
            ("our banking numbers + ChatGPT keep advice", ev(ChatGPT("x", SIMPLE.bank_at), min_bank)),
        ], best)

    # Specific keep claims: compare the options at the start of a turn (6 dice, 0 points).
    s = Solver(STANDARD, cap=CAP)
    print("\n=== ChatGPT's specific keep claims, start of turn (6 dice, 0 points) ===")
    print("  expected final turn score for each choice; * = best")

    def c(*d):
        return tuple(sum(1 for x in d if x == f) for f in range(1, 7))

    for roll in (c(1, 5, 2, 3, 4, 4), c(5, 5, 2, 3, 4, 6), c(1, 1, 2, 3, 4, 6), c(1, 5, 5, 2, 3, 6),
                 c(2, 2, 2, 1, 4, 6), c(2, 2, 2, 5, 4, 6), c(1, 1, 1, 5, 4, 6), c(3, 3, 3, 1, 4, 6),
                 c(4, 4, 4, 1, 3, 6)):
        ranked = s.ranked_keeps(0, 6, roll)
        line = "   ".join(f"{'*' if i == 0 else ' '}{fmt(kc)}: {v:.0f}" for i, (v, k, sc, kc) in enumerate(ranked))
        print(f"  roll {fmt(roll):12s} {line}")
