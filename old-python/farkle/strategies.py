"""Strategies. Interface used by both the exact evaluator and the dice simulator:

    keep(t, n, roll, opts) -> one of opts   (opts from scoring.keep_options: (dice_kept, score, kept_counts))
    bank(t, n) -> bool                       (t = turn total so far, n = dice you would roll next)
"""


class Optimal:
    name = "optimal (solver)"

    def __init__(self, solver):
        self.s = solver

    def keep(self, t, n, roll, opts):
        return self.s.best_keep(t, n, roll)

    def bank(self, t, n):
        return self.s.should_bank(t, n)


class Rules:
    """Simple human rules.

    bank_at[n]     : bank once your turn total is at least this with n dice left to roll (None = never)
    throwback_dice : when rolling at least this many dice ...
    throwback_under: ... and the roll's scoring dice are worth less than this ...
    throwback_turn : ... and your turn total before this roll is below this (dict by n, or one number),
                     keep ONE scoring die (a 1 if you have one, else a 5) and reroll the rest.
    first_roll_under: on the first roll of a turn, use this line instead of throwback_under.
    """

    def __init__(self, name, bank_at, throwback_dice=7, throwback_under=0, throwback_turn=None,
                 first_roll_under=None):
        self.name = name
        self.bank_at = bank_at
        self.throwback_dice = throwback_dice
        self.throwback_under = throwback_under
        self.throwback_turn = throwback_turn
        self.first_roll_under = first_roll_under

    def _turn_limit(self, n):
        tt = self.throwback_turn
        if tt is None:
            return float("inf")
        return tt.get(n, 0) if isinstance(tt, dict) else tt

    def _small(self, everything, under):
        if under == "singles":  # only loose 1s and 5s (no triple or special)
            kc = everything[2]
            return kc[0] <= 2 and kc[4] <= 2 and sum(kc) == kc[0] + kc[4]
        return everything[1] < under

    def keep(self, t, n, roll, opts):
        everything = opts[-1]  # most dice kept = all scoring dice
        first_roll = t == 0 and n == 6 and self.first_roll_under is not None
        under = self.first_roll_under if first_roll else self.throwback_under
        if (n >= self.throwback_dice and self._small(everything, under)
                and t < self._turn_limit(n) and everything[0] < n):
            singles = [o for o in opts if o[0] == 1]
            if singles:
                return singles[0]  # the best single die: 100 for a 1, else 50 for a 5
        return everything

    def bank(self, t, n):
        limit = self.bank_at[n or 6]
        return limit is not None and t >= limit


INF = float("inf")

# The recommended cheat sheet (see README):
#   1. Rolling 6 dice and the scoring dice are worth < 350 (< 500 on the turn's first roll)
#      -> keep ONE (a 1, else a 5), reroll 5.
#   2. Rolling 5 dice: same, but only while your turn total is under 500.
#   3. Otherwise keep every scoring die.
#   4. Bank at: 1-2 dice left 300, 3 dice 500, 4 dice 1050, 5 dice 3100, 6 dice never
#      (with the 500-minimum house rule, 1-2 dice become 500 automatically).
SIMPLE = Rules("simple rules", bank_at={1: 300, 2: 300, 3: 500, 4: 1050, 5: 3100, 6: None},
               throwback_dice=5, throwback_under=350, throwback_turn={6: INF, 5: 500},
               first_roll_under=500)
# Without a minimum to bank, the first-roll clause costs a little, so leave it out.
SIMPLE_NO_MIN = Rules("simple rules", bank_at=SIMPLE.bank_at, throwback_dice=5, throwback_under=350,
                      throwback_turn={6: INF, 5: 500})


def simple_rules(min_bank):
    return SIMPLE if min_bank else SIMPLE_NO_MIN


def bank_when_dice_left(name, threshold, min_dice):
    """Naive folk strategy: keep everything; bank at `threshold`, or when fewer than min_dice dice remain."""
    class Folk(Rules):
        def bank(self, t, n):
            return t >= threshold or (n or 6) < min_dice
    return Folk(name, {})
