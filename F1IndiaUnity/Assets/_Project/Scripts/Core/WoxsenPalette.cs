using UnityEngine;

namespace F1India.Core
{
    /// <summary>
    /// Single-source color palette for Woxsen University (Kamkole, Hyderabad).
    /// Architectural-model stylized low-poly: exposed Designhaaus concrete, dark steel,
    /// muted teal glazing, Woxsen coral accent, and warm Deccan plateau tones.
    /// </summary>
    public static class WoxsenPalette
    {
        // Architectural materials
        public static readonly Color RawConcrete       = Hex("#C9C4BA");
        public static readonly Color DarkConcrete      = Hex("#8D8980");
        public static readonly Color WarmPlaster       = Hex("#DDD5C7");
        public static readonly Color SteelCharcoal     = Hex("#2F353B");
        public static readonly Color BrushedMetal      = Hex("#A6B0B8");
        public static readonly Color GlazingTeal       = Hex("#5B8090");
        public static readonly Color WoxsenCoral       = Hex("#D94B57");
        public static readonly Color SolarDark         = Hex("#233447");
        public static readonly Color SignGreen         = Hex("#1F6B46");
        public static readonly Color GoalWhite         = Hex("#ECEAE2");
        public static readonly Color EssarBlue         = Hex("#1F4E8C");
        public static readonly Color VillageOchre      = Hex("#CFA978");
        public static readonly Color VillageBlue       = Hex("#7A9EB0");

        // Roads & markings
        public static readonly Color AsphaltRoad       = Hex("#3D4147");
        public static readonly Color HighwayAsphalt    = Hex("#36393F");
        public static readonly Color RoadLine          = Hex("#E6E1D3");
        public static readonly Color AsphaltMedianCurb = Hex("#B5AFA4");

        // Ground, offroad & farmland
        public static readonly Color DeccanEarth       = Hex("#9E7B56");
        public static readonly Color OffroadDirt       = Hex("#B3885E");
        public static readonly Color FieldOlive        = Hex("#737F50");
        public static readonly Color FieldHarvest      = Hex("#B89C68");
        public static readonly Color FieldDry          = Hex("#9E8D63");
        public static readonly Color CampusLawn        = Hex("#5A7D49");
        public static readonly Color TurfDeep          = Hex("#3F6B43");
        public static readonly Color TurfStripeAlt     = Hex("#497A4D");
        public static readonly Color CricketOutfield   = Hex("#5E864B");
        public static readonly Color CricketRing       = Hex("#C2AA81");
        public static readonly Color CourtBlue         = Hex("#3B6D8C");
        public static readonly Color CourtGreen        = Hex("#3D6E59");
        public static readonly Color TrackTerracotta   = Hex("#B55842");
        public static readonly Color WaterTurquoise    = Hex("#4C96A8");
        public static readonly Color WaterDeepTeal     = Hex("#1A596E");
        public static readonly Color CausticGlow       = Hex("#D8FFF6");
        public static readonly Color FresnelSkyRim     = Hex("#A6D5F7");
        public static readonly Color FresnelWarmRim    = Hex("#FFE6B3");

        // Foliage & rocks
        public static readonly Color FoliageDark       = Hex("#3E5C38");
        public static readonly Color FoliageMid        = Hex("#567545");
        public static readonly Color HedgeLush         = Hex("#3B6235");
        public static readonly Color Bougainvillea     = Hex("#C94A6A");
        public static readonly Color BarkBrown         = Hex("#5E4A3A");
        public static readonly Color GraniteRock       = Hex("#7D7971");
        public static readonly Color FlagSaffron       = Hex("#E07A2F");
        public static readonly Color SculptureLime     = Hex("#4F9A3C");
        public static readonly Color SssFoliageTint    = Hex("#A9D656");
        public static readonly Color SssPetalTint      = Hex("#FF7EA5");
        public static readonly Color SssFabricTint     = Hex("#FFBE6B");

        // Lighting & atmosphere
        public static readonly Color SunKey            = Hex("#FFF0D6");
        public static readonly Color SkyTop            = Hex("#2B6CB8");
        public static readonly Color SkyHorizon        = Hex("#DCE6F0");
        public static readonly Color CloudShadowBlue   = Hex("#6B82A1");
        public static readonly Color HydNightGlow      = Hex("#FFE2A6");
        public static readonly Color ShadowAmbient     = Hex("#5A6D82");
        public static readonly Color GroundBounce      = Hex("#6E5844");
        public static readonly Color FogTint           = Hex("#D7CCB8");
        public static readonly Color VolFogAmbient     = Hex("#8BA8C4");
        public static readonly Color VolFogScatter     = Hex("#FFE0A8");
        public static readonly Color AcesShadowTint    = Hex("#6C7D96");
        public static readonly Color AcesHighlightTint = Hex("#FFEAD0");
        public static readonly Color EmissiveWarm      = Hex("#FFE3A3");

        // Time-of-day & night lighting
        public static readonly Color SunsetSkyTop      = Hex("#3A5282");
        public static readonly Color SunsetHorizon     = Hex("#F29559");
        public static readonly Color SunsetSunKey      = Hex("#FFB866");
        public static readonly Color SunsetFogScatter  = Hex("#FFAE5C");
        public static readonly Color NightSkyTop       = Hex("#090F22");
        public static readonly Color NightHorizon      = Hex("#1C2C4A");
        public static readonly Color NightMoonKey      = Hex("#8FB4E8");
        public static readonly Color NightFogAmbient   = Hex("#1A2A44");
        public static readonly Color WindowWarmGlow    = Hex("#FFD685");
        public static readonly Color HeadlightWhite    = Hex("#FFF6E5");
        public static readonly Color TaillightRed      = Hex("#FF2430");

        // Indian road props, traffic & contact shadow
        public static readonly Color CurbYellow         = Hex("#E8B923");
        public static readonly Color AutoRickshawYellow = Hex("#F2C21A");
        public static readonly Color AutoRickshawGreen  = Hex("#1E6E43");
        public static readonly Color TruckSaffron       = Hex("#D95B26");
        public static readonly Color TruckBlue          = Hex("#2B5C8F");
        public static readonly Color ContactShadowDark  = Hex("#080A0E");
        public static readonly Color SkidMarkCharcoal   = Hex("#17191C");

        // F1 car, VFX & broadcast HUD
        public static readonly Color TireRubber        = Hex("#1D2024");
        public static readonly Color CarbonFiber       = Hex("#24282E");
        public static readonly Color AlloyRim          = Hex("#B8BFC6");
        public static readonly Color BrakeGlow         = Hex("#FF4E2A");
        public static readonly Color DrsFlame          = Hex("#42C6FF");
        public static readonly Color HudBg             = Hex("#12161C");
        public static readonly Color HudBorder         = Hex("#2E3642");
        public static readonly Color RpmGreen          = Hex("#4FD17B");
        public static readonly Color RpmAmber          = Hex("#F2B134");
        public static readonly Color RpmRed            = Hex("#E64552");
        public static readonly Color DustOchre         = Hex("#C49666");
        public static readonly Color SkidSmoke         = Hex("#D8D5CC");
        public static readonly Color SparkGold         = Hex("#FFD56B");

        private static Color Hex(string hex)
        {
            if (ColorUtility.TryParseHtmlString(hex, out Color c))
                return c;
            return Color.magenta;
        }
    }
}
