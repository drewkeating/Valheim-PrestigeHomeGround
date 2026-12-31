# Prestige Home Ground

A companion mod for **Emeraude Prestige**. Prestige makes weaker monsters ignore players in better armor. This mod keeps them hostile on their home ground: a monster that **spawned** inside a chosen place never ignores you, even after it follows you out.

Monsters that spawn in the wild still follow your Prestige settings.

## Settings

- **Dungeons** (13), **Villages and fortresses** (5) and **Smaller sites** (10): one switch each. All start on except Greydwarf camps and ruins, Skeleton ruins and graves, Swamp sites, Tar pits and Mistlands sites.
- **Other locations**: internal (prefab) names of more places, comma separated, for example ones added by other mods. `*` matches any text.

Changes apply without a restart, from the in-game settings menu or by saving the config file. Settings are server-synced: if the server has the mod, its values are used and only admins can change them.

## Install

Install on every player's game. Monster behavior runs on whichever player's PC is handling that area. Install it on the server too to enforce one set of settings.

## Good to know

- It goes by where the monster spawned, not by where you or it are now.
- A wild monster that spawns inside one of these places counts as coming from there.
- A monster that was already far from home when you installed the mod is only recognized after a player has loaded both it and its home.
