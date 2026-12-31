# Highest remaining risk: death, save reloads, and returning to the main menu

**Status: mechanism-based risk; not yet reproduced.**

In [src/BuildMap.cs, lines 199–233](src/BuildMap.cs#L199-L233), the camera sampler and Timer belong to the persistent Global blueprint, but their stop signal comes from the child widget's exported `HudVisible` state.

If the player or world is torn down before the visibility notification arrives, sampling may continue against an invalid context. Some native Shot paths assume that a valid local-player context exists, which gives this risk a concrete mechanism, but it has not been reproduced.

Prioritize death, save reloads, and main-menu transitions in the next verification pass. If a new crash dump implicates the Shot/player-provider path, bind sampling to the active player/world lifecycle rather than relying solely on visibility.
