# Design checks (run yourself on every draft)

Bring the owner only real findings, each as one short sentence plus the concrete case.

## Boundaries
For every formula and rule, set each variable to 0, its minimum, its maximum and one step past the maximum. Write down any value the system cannot use (division by zero, negative cost, infinite loop, unreachable tier, reward bigger than the thing it rewards).

## Feedback loops
Name each positive loop (richer gets richer faster) and each negative loop (catch-up). A positive loop with no cap or sink is a finding.

## Economy (any system that gives or takes currency, energy or items)
- Per currency: list faucets and sinks with an estimate per hour of normal play.
- Expected cost of one order item in energy: `cost(tier1) = energy_per_tap / p(tier1)`; `cost(tier n) = 2 × cost(tier n-1)` when made by merging. Order cost = sum over its items. Compare with the order reward.
- Time to finish a floor / chapter at expected rates, as a number of hours and sessions.
- A sink the MVP player cannot reach, or a currency that only accumulates, is a finding.

## Edge-case sweep
Zero energy · board full · storage full · max tier merge · last floor done · two rewards at once · app killed mid-animation or mid-reward · offline for 7 days · device clock moved back · tapping very fast · rotating device / small screen.

## Consistency
Same thing, two names → finding. Number here contradicts another GDD → finding. Rule depends on a system not in `01-systems.md` → finding.

## Implementability
Read each rule as a Unity programmer: could you code it without asking? Every "maybe", "around", "should feel" without a number is a finding.
