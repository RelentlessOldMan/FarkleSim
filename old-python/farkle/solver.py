"""Exact single-turn solver: maximize the expected points banked this turn.

State between rolls: (t, n) = points accumulated this turn, dice you would roll next.
After keeping dice that leave 0 dice, you have "hot dice" and n becomes 6 again.

    W(t, n) = max( t                       if banking is allowed,
                   R(t, n) )               value of rolling
    R(t, n) = sum over rolls of P(roll) * max over legal keeps of W(t + score, n - kept)
              (a Farkle roll is worth 0)

Every keep adds at least 50 points, so W at t only depends on larger t: we fill the table from
a high cap downward (backward induction) and the answer is exact up to the cap.
Above the cap we assume you bank, which is checked to be harmless (results don't move with the cap).
"""
from .scoring import STANDARD, all_rolls, keep_options

STEP = 50


class Solver:
    def __init__(self, rules=STANDARD, cap=50000, min_bank=0):
        self.rules = rules
        self.cap = cap
        self.N = cap // STEP
        self.min_bank = min_bank
        self.rolls = {n: [(roll, p, keep_options(rules, roll)) for roll, p in all_rolls(n)]
                      for n in range(1, 7)}
        self.W = [[0.0] * 7 for _ in range(self.N + 1)]
        self.R = [[0.0] * 7 for _ in range(self.N + 1)]
        self.solve()

    def can_bank(self, t):
        return t > 0 and t >= self.min_bank

    def w(self, i, n):
        if n == 0:
            n = 6
        return i * STEP if i >= self.N else self.W[i][n]

    def solve(self):
        for i in range(self.N, -1, -1):
            t = i * STEP
            for n in range(1, 7):
                r = 0.0
                for roll, p, opts in self.rolls[n]:
                    if opts:
                        r += p * max(self.w(i + s // STEP, n - k) for k, s, _ in opts)
                self.R[i][n] = r
                if i == self.N:
                    self.W[i][n] = t
                elif self.can_bank(t):
                    self.W[i][n] = max(t, r)
                else:
                    self.W[i][n] = r

    # ---- policy queries ------------------------------------------------------------
    def turn_ev(self):
        return self.R[0][6]

    def should_bank(self, t, n):
        """With t points and n dice to roll next (n=0 or 6 means hot dice), is banking optimal?"""
        i = t // STEP
        if i >= self.N:
            return True
        return self.can_bank(t) and t >= self.R[i][n or 6]

    def best_keep(self, t, n, roll):
        """Best (dice_kept, score, kept_counts) for this roll, or None on a Farkle."""
        opts = keep_options(self.rules, roll)
        if not opts:
            return None
        i = t // STEP
        return max(opts, key=lambda o: (self.w(i + o[1] // STEP, n - o[0]), -o[0]))

    def ranked_keeps(self, t, n, roll):
        i = t // STEP
        opts = keep_options(self.rules, roll)
        return sorted(((self.w(i + s // STEP, n - k), k, s, kc) for k, s, kc in opts), reverse=True)


def evaluate(strategy, rules=STANDARD, cap=50000, min_bank=0):
    """Exact expected turn score of any strategy (no simulation noise).

    strategy.keep(t, n, roll, opts) -> one element of opts
    strategy.bank(t, n) -> bool   (n = dice you would roll next; 6 after hot dice)
    """
    N = cap // STEP
    rolls = {n: [(roll, p, keep_options(rules, roll)) for roll, p in all_rolls(n)] for n in range(1, 7)}
    V = [[0.0] * 7 for _ in range(N + 1)]  # value of standing at (t, n) before the bank decision

    def v(i, n):
        n = n or 6
        return i * STEP if i >= N else V[i][n]

    for i in range(N - 1, -1, -1):
        t = i * STEP
        for n in range(1, 7):
            if t > 0 and t >= min_bank and strategy.bank(t, n):
                V[i][n] = t
                continue
            r = 0.0
            for roll, p, opts in rolls[n]:
                if opts:
                    k, s, _ = strategy.keep(t, n, roll, opts)
                    r += p * v(i + s // STEP, n - k)
            V[i][n] = r
    return V
