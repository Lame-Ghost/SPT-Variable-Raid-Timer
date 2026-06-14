# Ghost-VariableRaidTimer

Randomizes raid duration on every raid start based on each map's default escape time.


## Installation

Add the mod archive into [...]/SPT/user/mods/ 

The config.json must sit next to the DLL.

## Configuration

You can tweak the configuration of the mod using the config.json file:

{
    "MaxVariancePercent": 50,
    "Bias": 0.6,
    "MinimumRaidTimeMinutes": 10
}


### MaxVariancePercent

Maximum deviation from the map's base raid time, as a percentage.  
A value of `20` means the raid time can vary by up to +-20% of the base duration.


### Bias

Controls the probability of getting a longer or shorter raid.  
Uses an odds-ratio: `P(longer) = Bias / (1 + Bias)`

|   Value  | Effect                    |
|----------|---------------------------|
|    0     | Always shorter            |
|    0.33  | ~3 in 4 chance of shorter |
|    0.5   | ~2 in 3 chance of shorter |
|    1     | 50/50, no bias (default)  |
|    2     | ~2 in 3 chance of longer  |
|    3     | ~3 in 4 chance of longer  |
|    10    | Effectively always longer |


### MinimumRaidTimeMinutes

Hard floor in minutes. The randomized time will never go below this value regardless of variance.


## Notes

- Config is applied on server launched, values logged in the console

- Each raid start lead to a new raid duration value

- The server console will log the map name, delta, and final time on each raid. The mod runs three time for some reason, only the last roll is kept (not additive)

- Scav raids are affected. If this is undesirable, set `Bias` toward longer to compensate.
