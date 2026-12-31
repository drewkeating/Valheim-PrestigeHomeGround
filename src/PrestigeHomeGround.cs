using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using Jotunn.Utils;
using UnityEngine;

namespace PrestigeHomeGround
{
    // Companion to Emeraude Prestige. Emeraude makes monsters ignore players in better armor. This mod cancels that
    // for monsters that spawned inside a chosen location: they stay hostile there and wherever they follow you.
    [BepInPlugin(PluginGuid, "Prestige Home Ground", "1.0.0")]
    [BepInDependency("emeraude.prestige")]
    [BepInDependency(Jotunn.Main.ModGuid)]
    [NetworkCompatibility(CompatibilityLevel.ClientMustHaveMod, VersionStrictness.Minor)]
    [SynchronizationMode(AdminOnlyStrictness.IfOnServer)]
    public class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "scooby_drew902.valheim.prestigehomeground";
        private const float RetrySeconds = 5f;
        private static readonly int HomeKey = "scooby_drew902_prestige_home".GetStableHashCode();

        private sealed class Place
        {
            public string Section;
            public string Name;
            public string[] Locations;
            public ConfigEntry<bool> On;
            public bool Default = true;
        }

        private static Place P(string section, string name, string locations)
        {
            return new Place { Section = section, Name = name, Locations = locations.Split(',') };
        }

        // A place whose switch starts off.
        private static Place Off(string section, string name, string locations)
        {
            var place = P(section, name, locations);
            place.Default = false;
            return place;
        }

        private const string Dungeons = "2 - Dungeons";
        private const string Villages = "3 - Villages and fortresses";
        private const string Sites = "4 - Smaller sites";

        private static readonly Place[] Places =
        {
            P(Dungeons, "Burial Chambers", "Crypt2,Crypt3,Crypt4"),
            P(Dungeons, "Smouldering Tomb", "Hildir_crypt"),
            P(Dungeons, "Troll Caves", "TrollCave02"),
            P(Dungeons, "Bear Caves", "BearCave"),
            P(Dungeons, "Sunken Crypts", "SunkenCrypt4"),
            P(Dungeons, "Frost Caves", "MountainCave02"),
            P(Dungeons, "Howling Cavern", "Hildir_cave"),
            P(Dungeons, "Infested Mines", "Mistlands_DvergrTownEntrance1,Mistlands_DvergrTownEntrance2"),
            P(Dungeons, "Infested Citadel", "Mistlands_DvergrBossEntrance1"),
            P(Dungeons, "Putrid Holes", "MorgenHole1,MorgenHole2,MorgenHole3"),
            P(Dungeons, "Tomb of Lord Reto", "PlaceofMystery3"),
            P(Dungeons, "Morkhalla", "MorkBorg"),
            P(Dungeons, "Winding Tunnels", "TheHole01,TheDarkestHole"),

            P(Villages, "Draugr villages and farms", "WoodVillage1,WoodVillage2,WoodFarm1"),
            P(Villages, "Fuling villages", "GoblinCamp2,GoblinCamp2_1"),
            P(Villages, "Sealed Tower", "Hildir_plainsfortress"),
            P(Villages, "Charred Fortresses", "CharredFortress"),
            P(Villages, "Deep North village", "NorthVillage"),

            Off(Sites, "Greydwarf camps and ruins", "Greydwarf_camp1,Ruin1,Ruin2,WoodHouse6,WoodHouse11,WoodHouse13,StoneHouse3,StoneHouse4,Runestone_Greydwarfs"),
            Off(Sites, "Skeleton ruins and graves", "StoneTowerRuins03,StoneTowerRuins07,StoneTowerRuins07_sunk,StoneTowerRuins08,StoneTowerRuins08_sunk,StoneTowerRuins09,StoneTowerRuins09_sunk,StoneTowerRuins10,StoneTowerRuins10_sunk,HalfBurried_ForestCrypt,Dolmen01,Dolmen02,Dolmen03,CombatRuin01,ShipSetting01"),
            Off(Sites, "Swamp sites", "SwampRuin1,SwampRuin2,SwampHut1,SwampHut1_1,SwampHut2,SwampHut2_1,SwampHut3,SwampHut3_1,SwampHut4,SwampHut5,SwampWell1,Grave1,Runestone_Draugr,FireHole"),
            P(Sites, "Mountain ruins", "AbandonedLogCabin02,AbandonedLogCabin03,AbandonedLogCabin04,StoneTowerRuins04,StoneTowerRuins05,StoneTowerRuins05_leet"),
            P(Sites, "Drake nests", "DrakeNest01"),
            P(Sites, "Fuling outposts", "StoneTower1,StoneTower3,StoneHenge1,StoneHenge2,StoneHenge3,StoneHenge4,StoneHenge5,StoneHenge6,GoblinHut01,GoblinHut02,GoblinHut03,StoneHouse1_heath,StoneHouse2_heath,StoneHouse5_heath,Ruin3"),
            Off(Sites, "Tar pits", "TarPit1,TarPit1_1,TarPit2,TarPit2_1,TarPit3,TarPit3_1"),
            Off(Sites, "Mistlands sites", "Mistlands_GuardTower1_ruined_new,Mistlands_GuardTower1_ruined_new2,Mistlands_GuardTower3_ruined_new,Mistlands_Excavation3,Mistlands_RockSpire1,Mistlands_Giant1,Mistlands_Giant2"),
            P(Sites, "Ashlands sites", "AshlandRuins,FortressRuins,CharredRuins1,CharredRuins2,CharredRuins3,CharredRuins4,CharredStone_Spawner,CharredTowerRuins1,CharredTowerRuins2,CharredTowerRuins3,PlaceofMystery1,PlaceofMystery2,VoltureNest"),
            P(Sites, "Jotun site", "FimbulLocation01"),
        };

        private static BepInEx.Logging.ManualLogSource log;
        private static ConfigEntry<bool> enabledCfg;
        private static ConfigEntry<bool> logCfg;
        private static ConfigEntry<string> otherCfg;
        private static readonly Dictionary<ZDOID, float> nextTry = new Dictionary<ZDOID, float>();
        private static readonly AccessTools.FieldRef<List<Location>> allLocations =
            AccessTools.StaticFieldRefAccess<List<Location>>(AccessTools.Field(typeof(Location), "s_allLocations"));
        private Harmony harmony;
        private FileSystemWatcher watcher;
        private volatile bool fileChanged;
        private float reloadAt = -1f;

        private void Awake()
        {
            log = Logger;
            enabledCfg = Config.Bind("1 - General", "Enabled", true, Synced("Turn the whole mod on or off."));
            logCfg = Config.Bind("1 - General", "Log details", false, "Log each monster's home location when it is first found.");
            foreach (Place place in Places)
            {
                place.On = Config.Bind(place.Section, place.Name, place.Default,
                    Synced("Monsters that spawned here never ignore players. Location names: " + string.Join(", ", place.Locations)));
            }
            otherCfg = Config.Bind("5 - Other", "Other locations", "",
                Synced("More locations, comma separated, by their internal (prefab) name, for example ones added by other mods. * matches any text."));

            var target = AccessTools.Method(AccessTools.TypeByName("EmeraudePrestige.Prestige"), "Ignores");
            if (target == null)
            {
                Logger.LogError("Emeraude Prestige has changed and this version can't hook it. The mod does nothing.");
                return;
            }
            harmony = new Harmony(PluginGuid);
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(Plugin), nameof(IgnoresPostfix)));

            // Pick up edits to the config file while the game or server is running.
            watcher = new FileSystemWatcher(Path.GetDirectoryName(Config.ConfigFilePath), Path.GetFileName(Config.ConfigFilePath));
            watcher.Changed += (sender, args) => fileChanged = true;
            watcher.Created += (sender, args) => fileChanged = true;
            watcher.Renamed += (sender, args) => fileChanged = true;
            watcher.EnableRaisingEvents = true;
            Logger.LogInfo("Prestige Home Ground 1.0.0 loaded.");
        }

        private void Update()
        {
            float now = Time.realtimeSinceStartup;
            if (fileChanged)
            {
                fileChanged = false;
                reloadAt = now + 1f;
            }
            if (reloadAt < 0f || now < reloadAt) return;
            reloadAt = -1f;
            // A player on a server with the mod keeps the server's values; re-reading the local file would undo them.
            if (ZNet.instance && !ZNet.instance.IsServer() && ModCompatibility.IsModuleOnServer(this)) return;
            try { Config.Reload(); }
            catch (IOException) { reloadAt = now + 1f; }
        }

        private static ConfigDescription Synced(string text)
        {
            return new ConfigDescription(text + " Server-synced: if the server has this mod, its value is used and only admins can change it.",
                null, new ConfigurationManagerAttributes { IsAdminOnly = true });
        }

        private void OnDestroy()
        {
            if (harmony != null) harmony.UnpatchSelf();
            if (watcher != null) watcher.Dispose();
        }

        // __0 = the MonsterAI, __1 = the monster, as Emeraude's Ignores(ai, monster, target) takes them.
        private static void IgnoresPostfix(Character __1, ref bool __result)
        {
            if (!__result || !enabledCfg.Value || __1 == null) return;
            string home = HomeOf(__1);
            if (home != null && IsChosen(home)) __result = false;
        }

        // The name of the location the monster spawned in, or null. Found while that location is loaded and then saved
        // on the monster, so it still counts after the monster has followed a player far away.
        private static string HomeOf(Character monster)
        {
            var view = monster.GetComponent<ZNetView>();
            if (view == null || !view.IsValid()) return null;
            ZDO zdo = view.GetZDO();
            string saved = zdo.GetString(HomeKey, "");
            if (saved.Length > 0) return saved;

            float next;
            if (nextTry.TryGetValue(zdo.m_uid, out next) && Time.time < next) return null;
            if (nextTry.Count > 2000) nextTry.Clear();
            nextTry[zdo.m_uid] = Time.time + RetrySeconds;

            Vector3 spawn = zdo.GetVec3(ZDOVars.s_spawnPoint, monster.transform.position);
            string found = FindLocation(spawn);
            if (found == null) return null;
            if (view.IsOwner()) zdo.Set(HomeKey, found);
            if (logCfg.Value) log.LogInfo(Utils.GetPrefabName(monster.gameObject) + " is at home in " + found);
            return found;
        }

        // Where locations overlap, a chosen one wins.
        private static string FindLocation(Vector3 point)
        {
            bool interior = Character.InInterior(point);
            string first = null;
            foreach (Location location in allLocations())
            {
                bool inside = interior
                    ? location.m_hasInterior && ZoneSystem.GetZone(point) == ZoneSystem.GetZone(location.transform.position)
                    : Utils.DistanceXZ(location.transform.position, point) < location.m_exteriorRadius;
                if (!inside) continue;
                string name = Utils.GetPrefabName(location.gameObject);
                if (IsChosen(name)) return name;
                if (first == null) first = name;
            }
            return first;
        }

        private static bool IsChosen(string location)
        {
            foreach (Place place in Places)
            {
                if (place.On.Value && Array.IndexOf(place.Locations, location) >= 0) return true;
            }
            foreach (string raw in otherCfg.Value.Split(','))
            {
                string name = raw.Trim();
                if (name.Length == 0) continue;
                if (name.IndexOf('*') < 0)
                {
                    if (string.Equals(name, location, StringComparison.OrdinalIgnoreCase)) return true;
                }
                else if (Regex.IsMatch(location, "^" + Regex.Escape(name).Replace("\\*", ".*") + "$", RegexOptions.IgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
