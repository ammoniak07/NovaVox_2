using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace NovaVox.Core.GameLog;

/// <summary>
/// Port de la résolution de noms de destination de game_log_watcher.py
/// (identifiants bruts du Game.log de Star Citizen -> noms prononçables).
/// Logique pure, sans dépendance à Windows.
/// </summary>
public static partial class GameLogDestinations
{
    [GeneratedRegex("objectcontainer[_\\s]*", RegexOptions.IgnoreCase)]
    private static partial Regex ObjectContainerPrefixRegex();

    [GeneratedRegex(@"^rs[_-][a-z]+[_-](?<sys1>[a-z]+)[_-](?<sys2>[a-z]+)[_-]jp\d*$")]
    private static partial Regex JumpPointIdRegex();

    [GeneratedRegex(@"^OOC_(?<system>[A-Za-z]+)_\d+[a-z]?_(?<body>[A-Za-z0-9]+)$")]
    private static partial Regex OocLocationRegex();

    [GeneratedRegex(@"_\d{10,}$")]
    private static partial Regex InstanceSuffixLongRegex();

    [GeneratedRegex(@"_\d{6,}$")]
    private static partial Regex InstanceSuffixRegex();

    [GeneratedRegex(@"\s\d{6,}$")]
    private static partial Regex InstanceSuffixSpaceRegex();

    [GeneratedRegex("^MISSION_QT_")]
    private static partial Regex MissionQtPrefixRegex();

    /// <summary>
    /// Format d'identifiant "RR_P{système}_L{point}" (ex. "RR_P6_L5") vu dans
    /// la ligne RequestLocationInventory (vrai Game.log, 30/09/2026) —
    /// désigne le même lieu que "rs ext pyro{système} l{point}" déjà connu
    /// (ex. Megumi Ravitaillement = pyro6 l5), mais avec une abréviation
    /// différente selon le sous-système du jeu qui l'émet. Sans cette
    /// équivalence, ces identifiants ne correspondaient à aucune entrée du
    /// catalogue et retombaient sur un repli générique.
    /// </summary>
    /// (Aussi "rr p3 leo" : la station LEO du système, ex. Orbituary = pyro3 leo.)
    [GeneratedRegex(@"^rr p(?<system>\d+) (?:l(?<point>\d+)|(?<leo>leo))$")]
    private static partial Regex RrPyroStationIdRegex();

    /// <summary>
    /// Même sous-système que RrPyroStationIdRegex, mais pour les stations
    /// "Leo" nommées par système plutôt que par numéro (ex. "RR_CRU_LEO" vu
    /// dans un vrai Game.log, 30/09/2026, alors que le joueur était à
    /// Seraphim Station = "rs ext cru leo1") — le numéro de station (souvent
    /// implicite "1", seule variante rencontrée jusqu'ici) est parfois omis
    /// par ce sous-système alors qu'il fait partie de la clé canonique.
    /// </summary>
    [GeneratedRegex(@"^rr (?<system>[a-z]+) leo(?<num>\d*)$")]
    private static partial Regex RrLeoStationIdRegex();

    /// <summary>Réécrit un identifiant déjà normalisé (espaces) vers la forme canonique attendue par le reste de la résolution, si un format alternatif connu le désigne.</summary>
    [GeneratedRegex(@"^stanton\d+[a-z]? shubin(?:mining)? (?<site>.+)$")]
    private static partial Regex ShubinMineIdRegex();

    [GeneratedRegex(@"^stanton\d+[a-z]? distributioncentre (?<company>[a-z]+) (?<site>.+)$")]
    private static partial Regex DistributionCentreIdRegex();



    /// <summary>"stanton3b arccorp area045" ou "stanton2c arccorpmining area157" (variante vue sur Yela, 10/2026).</summary>
    [GeneratedRegex(@"^stanton\d+[a-z]? arccorp(?:mining)? (?<site>.+)$")]
    private static partial Regex ArcCorpMineIdRegex();

    [GeneratedRegex(@"^stanton\d+[a-z]? hurdynmining hdms ?(?<site>.+)$")]
    private static partial Regex HurstonMiningIdRegex();

    [GeneratedRegex(@"^stanton\d+[a-z]? rayarihydro (?<site>.+)$")]
    private static partial Regex RayariResearchIdRegex();

    /// <summary>"nyx tsg qvextractionstation 019" : stations QV numérotées (ATC_Kaboos = "QV Logistics" dans le global.ini).</summary>
    [GeneratedRegex(@"^(?<system>[a-z]+) tsg qvextractionstation (?<num>\d+)$")]
    private static partial Regex QvExtractionStationIdRegex();

    /// <summary>"stanton3b asd delve facility 007" : installations ASD numérotées, sur une lune ou une planète.</summary>
    [GeneratedRegex(@"^(?<body>stanton\d+[a-z]?|pyro\d+[a-z]?|nyx\d+[a-z]?) asd (?<kind>[a-z]+) facility (?<num>\d+)$")]
    private static partial Regex AsdFacilityIdRegex();

    /// <summary>"mission qt distress beacon supportattackedship" : balises de mission (le reste précise le type de mission).</summary>
    [GeneratedRegex(@"^mission qt (?:(?<kind>distress|quantum|bounty|patrol|rendezvous) )?beacon(?: (?<rest>.+))?$")]
    private static partial Regex MissionBeaconIdRegex();

    /// <summary>Noms des balises, d'après mission_items_QT*Beacon du global.ini (pas de texte pour bounty : "Balise de prime").</summary>
    private static readonly IReadOnlyDictionary<string, string> BeaconKinds = new Dictionary<string, string>
    {
        [""] = "Balise de mission",
        ["distress"] = "Balise de détresse",
        ["quantum"] = "Balise quantique",
        ["bounty"] = "Balise de prime",
        ["patrol"] = "Balise de patrouille",
        ["rendezvous"] = "Balise de rendez-vous",
    };

    /// <summary>Précision ajoutée au nom d'une balise selon la suite de l'identifiant ; une suite inconnue est ignorée.</summary>
    private static readonly IReadOnlyDictionary<string, string> BeaconDetails = new Dictionary<string, string>
    {
        ["explorationrange"] = "d'exploration",
        ["shortrange salvage"] = "de récupération (courte portée)",
        ["shortrange"] = "(courte portée)",
        ["longrange"] = "(longue portée)",
        ["salvage"] = "de récupération",
        ["supportattackedship"] = "(vaisseau attaqué)",
        ["minningasteroidbase"] = "(base minière sur astéroïde)",
        ["miningasteroidbase"] = "(base minière sur astéroïde)",
        ["tsg"] = "TSG",
    };

    private static string SiteNumber(string digits) => int.TryParse(digits, out var n) ? n.ToString() : digits;

    /// <summary>Sites numérotés d'une même famille ("stanton4a shubin smca 6" -> "Mine Shubin SMCA6") : un seul motif plutôt qu'une entrée de catalogue par site.</summary>
    private static string? HumanizeNumberedSite(string normalized)
    {
        foreach (var (regex, prefix, upperCase) in new (Regex, string, bool)[]
        {
            (ShubinMineIdRegex(), "Mine Shubin", true),
            (ArcCorpMineIdRegex(), "Mine ArcCorp", false),
            (HurstonMiningIdRegex(), "HDMS", false),
        })
        {
            var match = regex.Match(normalized);
            if (!match.Success) continue;
            var site = match.Groups["site"].Value.Replace(" ", "");
            return $"{prefix} {(upperCase ? site.ToUpperInvariant() : char.ToUpperInvariant(site[0]) + site[1..])}";
        }
        var rayari = RayariResearchIdRegex().Match(normalized);
        if (rayari.Success)
        {
            var site = rayari.Groups["site"].Value.Replace(" ", "");
            return $"Rayari {char.ToUpperInvariant(site[0]) + site[1..]} Research";
        }

        var centre = DistributionCentreIdRegex().Match(normalized);
        if (centre.Success)
        {
            var companyName = centre.Groups["company"].Value == "covalex" ? "Covalex " : "";
            return $"Centre de Distribution {companyName}{centre.Groups["site"].Value.Replace(" ", "").ToUpperInvariant()}";
        }

        var qv = QvExtractionStationIdRegex().Match(normalized);
        if (qv.Success)
        {
            var name = $"Station d'extraction QV {SiteNumber(qv.Groups["num"].Value)}";
            return SystemNames.TryGetValue(qv.Groups["system"].Value, out var system) ? $"{name} ({system})" : name;
        }

        var asd = AsdFacilityIdRegex().Match(normalized);
        if (asd.Success)
        {
            var kind = asd.Groups["kind"].Value;
            var name = $"Installation ASD {char.ToUpperInvariant(kind[0]) + kind[1..]} {SiteNumber(asd.Groups["num"].Value)}";
            return LiveLocationNames.TryGetValue(asd.Groups["body"].Value, out var body) ? $"{name} ({body})" : name;
        }

        var beacon = MissionBeaconIdRegex().Match(normalized);
        if (beacon.Success)
        {
            var name = BeaconKinds[beacon.Groups["kind"].Value];
            return BeaconDetails.TryGetValue(beacon.Groups["rest"].Value, out var detail) ? $"{name} {detail}" : name;
        }
        return null;
    }

    private static string NormalizeKnownIdSynonyms(string normalized)
    {
        var rrPyroMatch = RrPyroStationIdRegex().Match(normalized);
        if (rrPyroMatch.Success)
            return rrPyroMatch.Groups["leo"].Success
                ? $"rs ext pyro{rrPyroMatch.Groups["system"].Value} leo"
                : $"rs ext pyro{rrPyroMatch.Groups["system"].Value} l{rrPyroMatch.Groups["point"].Value}";

        var rrLeoMatch = RrLeoStationIdRegex().Match(normalized);
        if (rrLeoMatch.Success)
        {
            var num = rrLeoMatch.Groups["num"].Value;
            return $"rs ext {rrLeoMatch.Groups["system"].Value} leo{(num.Length == 0 ? "1" : num)}";
        }

        return normalized;
    }

    /// <summary>Alias connus pour des identifiants internes qui ne ressemblent à rien une fois "underscore -> espace".</summary>
    public static readonly IReadOnlyDictionary<string, string> KnownLocationAliases = new Dictionary<string, string>
    {
        ["rs ext cru leo1"] = "Seraphim Station",
        ["rs ext hur leo1"] = "Everus Harbor",
        ["rs ext mic leo1"] = "Port Tressler",
        ["rs ext arc leo1"] = "Baijini Point",

        ["loc rr s1 l1"] = "Green Glade Station HUR L1",
        ["loc rr s1 l2"] = "Faithful Dream Station",
        ["loc rr s1 l3"] = "Thundering Express Station HUR L 3",
        ["loc rr s1 l4"] = "Melodic Fields Station",
        ["loc rr s1 l5"] = "High Course Station HUR L5",
        ["loc rr s2 l1"] = "Ambitious Dream Station",
        ["loc rr s2 l4"] = "Shallow Fields Station",
        ["loc rr s2 l5"] = "Beautiful Glen Station",
        ["loc rr s3 l1"] = "Wide Forest Station",
        ["loc rr s3 l2"] = "Lively Pathway Station",
        ["loc rr s3 l3"] = "Modern Express Station",
        ["loc rr s3 l4"] = "Faint Glen Station",
        ["loc rr s3 l5"] = "Yellow Core Station",
        ["loc rr s4 l1"] = "Shallow Frontier Station",
        ["loc rr s4 l2"] = "Long Forest Station",
        ["loc rr s4 l3"] = "Endless Odyssey Station",
        ["loc rr s4 l4"] = "Crossroads Station",
        ["loc rr s4 l5"] = "Modern Icarus Station MIC L5",
        ["rr mic l5"] = "Modern Icarus Station MIC L5",
        ["rr arc l4"] = "Faint Glen Station",
        ["rr hur l2"] = "Faithful Dream Station",
        ["rr hur l1"] = "Green Glade Station HUR L1",
        ["rr hur l3"] = "Thundering Express Station HUR L 3",
        ["rr hur l5"] = "High Course Station HUR L5",
        ["rr hur l4"] = "Melodic Fields Station",
        ["rr arc l2"] = "Lively Pathway Station",
        ["rr arc l3"] = "Modern Express Station",
        ["rr arc l5"] = "Yellow Core Station",
        ["rr mic l1"] = "Shallow Frontier Station",
        ["rr mic l2"] = "Long Forest Station",
        ["rr mic l4"] = "Crossroads Station",
        // Noms confirmés par les clés RR_* du global.ini du jeu (10/2026).
        ["rr arc l1"] = "Wide Forest Station",
        ["rr cru l1"] = "Ambitious Dream Station",
        ["rr cru l4"] = "Shallow Fields Station",
        ["rr cru l5"] = "Beautiful Glen Station",
        ["rr mic l3"] = "Endless Odyssey Station",

        ["loc rs ext stan terra jp1"] = "Terra Gateway (Stanton)",
        ["loc rs ext stan magnus jp1"] = "Nyx Gateway (Stanton)",
        ["loc rs ext stan pyro jp1"] = "Pyro Gateway (Stanton)",
        ["rr jp stantonpyro"] = "Pyro Gateway (Stanton)",
        ["rr jp pyrostanton"] = "Stanton Gateway (Pyro)",
        ["rr jp stantonmagnus"] = "Nyx Gateway (Stanton)",
        // Plusieurs portes distinctes portent le même nom affiché "Stanton
        // Gateway" (une par système relié à Stanton -- confirmé par
        // l'utilisateur : une dans Nyx, une dans Pyro ci-dessus) ; "nyxcastra"
        // est l'identifiant interne de celle du système Nyx, malgré "castra"
        // dans son nom.
        ["rr jp nyxcastra"] = "Stanton Gateway (Nyx)",
        ["rr jp pyronyx"] = "Nyx Gateway (Pyro)",
        ["rr jp nyxpyro"] = "Pyro Gateway (Nyx)",

        ["ooc stanton"] = "l'étoile Stanton",
        ["ooc stanton2 l2"] = "CRU L 2",
        ["ooc stanton2 l3"] = "CRU L3",
        ["ab collector gas stanton1"] = "Wikelo's Emporium - Dasi Station",
        ["ab collector gas stanton4"] = "Wikelo's Emporium - Kinga Station",
        ["ab collector gas stanton2"] = "Wikelo emporium selo station",
        ["ab mine stanton3 med 005"] = "Base minière DYV-JKE",
        ["rs ext arc l001"] = "Lively Pathway Station",

        ["ooc stanton 1 hurston"] = "Hurston",
        ["ooc stanton 1a ariel"] = "Ariel",
        ["ooc stanton 1b aberdeen"] = "Aberdeen",
        ["ooc stanton 1c magda"] = "Magda",
        ["ooc stanton 1d ita"] = "Ita",
        ["ooc stanton 2 crusader"] = "Crusader",
        ["ooc stanton 2a cellin"] = "Cellin",
        ["ooc stanton 2b daymar"] = "Daymar",
        ["ooc stanton 2c yela"] = "Yela",
        ["ooc stanton 3 arccorp"] = "ArcCorp",
        ["ooc stanton 3a lyria"] = "Lyria",
        ["ooc stanton 3b wala"] = "Wala",
        ["ooc stanton 4 microtech"] = "microTech",
        ["ooc stanton 4a calliope"] = "Calliope",
        ["ooc stanton 4b clio"] = "Clio",
        ["ooc stanton 4c euterpe"] = "Euterpe",

        ["lorville city"] = "Lorville",
        ["stanton1 lorville"] = "Lorville",
        ["grimhex"] = "GrimHEX",
        ["navpoint dynamic"] = "NavPoint Dynamic",
        ["area18 city"] = "Area 18",
        ["stanton3 area18"] = "Area 18",
        ["orison loc"] = "Orison",
        ["stanton2 orison"] = "Orison",
        ["stanton4 newbabbage"] = "NewBabbage",
        ["newbabbage loc"] = "NewBabbage",
        ["ooc stanton1 commarray"] = "Réseau de communications Hurston",
        ["ooc stanton2 commarray"] = "Antenne de communication Crusader",
        ["ooc stanton3 commarray"] = "Réseau de communications ArcCorp",
        ["ooc stanton4 commarray"] = "Réseau de communications microTech",

        ["pyrostar"] = "l'étoile Pyro",
        ["pyro1"] = "Pyro I",
        ["pyro2"] = "Monox",
        ["pyro3"] = "Bloom",
        ["pyro5"] = "Pyro V",
        ["pyro5b"] = "Vatra",
        ["pyro5c"] = "Adir",
        ["pyro5e"] = "Fuego",
        ["pyro5f"] = "Vuur",
        ["pyro6"] = "Terminus",

        ["rs ext pyro6 leo"] = "Ruine Station",
        ["rs ext pyro3 leo"] = "Orbituary",

        ["rs ext pyro2 l4"] = "Checkmate",
        ["rs ext pyro3 l1"] = "Station-service Starlight",
        ["rs ext pyro3 l3"] = "Patch City",
        ["rs ext pyro5 l2"] = "Gaslight",
        ["rs ext pyro5 l4"] = "Rod's Fuel 'N Supplies",
        ["rs ext pyro5 l5"] = "Rat's Nest",
        ["p5 l3"] = "Pyro 5 L3",
        ["rs ext pyro6 l3"] = "Endgame",
        // "Nyx Gateway" auparavant : le global.ini du jeu nomme RR_P6_L4
        // "Dudley & Daughters" ; la vraie Nyx Gateway de Pyro est Pyro_Nyx_JPStation.
        ["rs ext pyro6 l4"] = "Dudley & Daughters",
        ["rs ext pyro6 l5"] = "Megumi Ravitaillement",

        ["social 001 keeger segment rckcrk 095"] = "Qv Breaker Station",
        ["social 001 keeger segment rckcrk 101"] = "Qv Breaker Station",
        ["social 001 keeger segment rckcrk 102"] = "Qv Breaker Station",
        ["social 001 keeger segment rckcrk 105"] = "Qv Breaker Station",
        ["social 001 keeger segment rckcrk 112"] = "Qv Breaker Station",
        ["asteroidclusterbase nyx social keeger 002"] = "Qv Breaker Station BRK 425",
        ["rs asmbl keeger 01"] = "Station-service Alpha de l'Alliance du Peuple",
        ["rs asmbl keeger 02"] = "Station-service Delta de l'Alliance du Peuple",
        ["rs asmbl keeger 03"] = "Station-service Theta de l'Alliance du Peuple",
        ["rs asmbl keeger 04"] = "Station-service Lambda de l'Alliance du Peuple",

        ["glaciemring transitpoint alpha"] = "point de transit Glaciem Alpha",
        ["glaciemring transitpoint bravo"] = "point de transit Glaciem Bravo",
        ["glaciemring transitpoint charlie"] = "point de transit Glaciem Charlie",

        ["nyxstar"] = "l'étoile Nyx",
        ["levski all 001"] = "Levski",
        ["nyx levski"] = "Levski",
        ["partymembermarker"] = "Membre du groupe",
        ["nyx kaboos"] = "QV Logistics",
    };

    /// <summary>
    /// Retire de <paramref name="userAliases"/> (AiConfig.GameLogDestinationAliases)
    /// toute entrée dont la clé existe déjà dans KnownLocationAliases, ou
    /// est résoluble par l'algorithme de point de saut (rs_..._jp...) — ces
    /// entrées personnelles ne faisaient que dupliquer un nom déjà géré
    /// d'origine (parfois avec un texte devenu périmé, voire faux pour un
    /// point de saut ajouté à SystemNames après coup), sans plus jamais en
    /// être la source une fois supprimées : GameLogAnnouncer.MaybeRegisterDestinationAlias
    /// n'en recrée plus pour un lieu déjà couvert par le catalogue ou
    /// l'algorithme (voir ce correctif). Retourne true si quelque chose a
    /// été supprimé.
    /// </summary>
    public static bool PruneAliasesCoveredByCatalog(Dictionary<string, string> userAliases)
    {
        var toRemove = userAliases
            .Where(kv => KnownLocationAliases.ContainsKey(kv.Key) || IsJumpPointResolvable(kv.Key) ||
                         // Site numéroté : seulement l'entrée restée telle que détectée,
                         // jamais un nom choisi par l'utilisateur (ex. "stanton2c
                         // arccorpmining area157" renommé "Installation minière Arccorp 157"
                         // avant que le motif ArcCorp ne reconnaisse "arccorpmining").
                         (HumanizeNumberedSite(kv.Key) is not null && IsUneditedAlias(kv.Key, kv.Value)))
            .Select(kv => kv.Key).ToList();
        foreach (var key in toRemove) userAliases.Remove(key);
        return toRemove.Count > 0;
    }

    /// <summary>Valeur vide, simple recopie de l'identifiant détecté, ou début du nom que le catalogue donne déjà (ex. "Mine Shubin" pour "Mine Shubin SMCA6").</summary>
    public static bool IsUneditedAlias(string key, string value) =>
        value.Trim().Length == 0 || NormalizeForAliasLookup(value) == key ||
        // Nom proposé par défaut pour une balise : identifiant sans "MISSION_QT_".
        "mission qt " + NormalizeForAliasLookup(value) == key ||
        (HumanizeNumberedSite(key) is { } site && site.StartsWith(value.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// True si <paramref name="normalizedKey"/> (déjà passé par NormalizeForAliasLookup,
    /// donc séparé par des espaces) correspond au format d'un point de saut
    /// dont le système d'arrivée est connu — reconstruit la forme à
    /// underscore attendue par JumpPointIdRegex plutôt que de dupliquer le motif.
    /// </summary>
    private static bool IsJumpPointResolvable(string normalizedKey)
    {
        var jumpMatch = JumpPointIdRegex().Match(normalizedKey.Replace(' ', '_'));
        return jumpMatch.Success && SystemNames.ContainsKey(jumpMatch.Groups["sys2"].Value);
    }

    /// <summary>
    /// Fusionne dans <paramref name="userAliases"/> les entrées dont la clé
    /// ne diffère que par un numéro d'instance aléatoire final (6 chiffres
    /// ou plus, ex. "mission qt bounty beacon 816657711603") — chaque
    /// nouvelle rencontre du même lieu générique créait sa propre entrée
    /// avant que NormalizeForAliasLookup ne retire ce suffixe de la clé.
    /// Retourne true si quelque chose a changé.
    /// </summary>
    public static bool CollapseInstanceSuffixedAliases(Dictionary<string, string> userAliases)
    {
        var changed = false;
        foreach (var key in userAliases.Keys.ToList())
        {
            var collapsed = InstanceSuffixSpaceRegex().Replace(key, "");
            if (collapsed == key) continue;
            if (!userAliases.ContainsKey(collapsed))
                userAliases[collapsed] = userAliases[key];
            userAliases.Remove(key);
            changed = true;
        }
        return changed;
    }

    public static readonly IReadOnlyDictionary<string, string> SystemNames = new Dictionary<string, string>
    {
        ["arc"] = "ArcCorp",
        ["cru"] = "Crusader",
        ["hur"] = "Hurston",
        ["mic"] = "microTech",
        ["pyro"] = "Pyro",
        ["stan"] = "Stanton",
        ["nyx"] = "Nyx",
        ["magnus"] = "Magnus",
        ["terra"] = "Terra",
        ["castra"] = "Castra",
    };

    public static readonly IReadOnlyDictionary<string, string> StationByPlanet = new Dictionary<string, string>
    {
        ["hurston"] = "Everus Harbor",
        ["crusader"] = "Seraphim Station",
        ["arccorp"] = "Baijini Point",
        ["microtech"] = "Port Tressler",
    };

    /// <summary>Identifiants bruts partagés par plusieurs lieux réels différents (ex. "RestStop").</summary>
    public static readonly IReadOnlySet<string> AmbiguousSharedDestinationIds = new HashSet<string> { "reststop" };

    public static readonly IReadOnlyDictionary<string, string> LandingZoneToPlanet = new Dictionary<string, string>
    {
        ["lorville"] = "hurston",
        ["area18"] = "arccorp",
        ["orison"] = "crusader",
        ["newbabbage"] = "microtech",
    };

    /// <summary>
    /// Noms de lieux lus dans le global.ini LOCAL du joueur (voir
    /// GameLogLocalization) pour la session en cours, indexés par clé
    /// normalisée comme KnownLocationAliases — jamais redistribués par
    /// NovaVox, juste lus sur la machine du joueur, dans la langue de la
    /// traduction qu'il a installée. Consultés APRÈS le catalogue intégré
    /// (qui garde la main sur les noms déjà choisis à la main) et après les
    /// alias de l'utilisateur.
    /// </summary>
    private static readonly ConcurrentDictionary<string, string> LiveLocationNames = new(StringComparer.Ordinal);

    [GeneratedRegex(@"^(stanton|pyro|nyx|castra|magnus|terra|rr_|asteroid|ab_mine|levski|lorville|area18|orison|newbab|grim|glaciem|keeger|social|[a-z]+_jumppoint)", RegexOptions.IgnoreCase)]
    private static partial Regex LiveLocationKeyRegex();

    /// <summary>Entrées du global.ini qui ne sont pas des destinations (cliniques, entrées, hangars, textes d'interface...).</summary>
    [GeneratedRegex(@"(desc|_clinic|_entrance|_add$|hangar|_floor|courier_org|approaching|_hospital|stationdecal|cargobay|tooltip|_title|_body|_text|_info|_hint|_marker|_mission|_contract|_shop|_kiosk|_lore|_short|residences)", RegexOptions.IgnoreCase)]
    private static partial Regex LiveLocationNoiseRegex();

    /// <summary>Filtre de clés à passer à GameLogLocalization.ReadKeyedValues pour RegisterLiveLocationNames.</summary>
    public static bool IsLiveLocationKey(string key) =>
        !key.Contains(',') && LiveLocationKeyRegex().IsMatch(key) && !LiveLocationNoiseRegex().IsMatch(key)
        // Textes d'interface du système Nyx ("NYX_DecryptionSuccessful"...), sauf les vrais lieux.
        && !(key.StartsWith("NYX_", StringComparison.Ordinal) && !Regex.IsMatch(key, "station|base|transit", RegexOptions.IgnoreCase));

    /// <summary>
    /// Remplace les noms de lieux de la session par ceux du global.ini du
    /// joueur (clé brute -> texte), ex. "AsteroidCluster_MiningBase_
    /// Stanton01_Medium_08" -> "Base minière #ODD-E9B". Ignore les textes
    /// vides, trop longs (phrase plutôt que nom) ou multi-lignes.
    /// </summary>
    public static void RegisterLiveLocationNames(IReadOnlyDictionary<string, string> rawKeyToName)
    {
        LiveLocationNames.Clear();
        foreach (var (rawKey, rawName) in rawKeyToName)
        {
            if (!IsLiveLocationKey(rawKey)) continue;
            var name = rawName.Trim();
            if (name.Length == 0 || name.Length > 70 || name.Contains("\\n") || name.Equals(rawKey, StringComparison.OrdinalIgnoreCase)) continue;
            var key = NormalizeKnownIdSynonyms(NormalizeForAliasLookup(StripObjectContainerPrefix(rawKey)));
            if (key.Length == 0 || KnownLocationAliases.ContainsKey(key)) continue;
            var jumpStation = JumpStationKeyRegex().Match(rawKey);
            if (jumpStation.Success && !name.Contains('('))
            {
                var host = jumpStation.Groups["host"].Value;
                name = $"{name} ({char.ToUpperInvariant(host[0])}{host[1..].ToLowerInvariant()})";
            }
            LiveLocationNames[key] = name;
        }
    }

    /// <summary>
    /// "Nyx Gateway (Pyro)" : plusieurs stations de saut portent le même nom
    /// dans le jeu (une Nyx Gateway côté Stanton ET une côté Pyro...) — le
    /// système où se trouve la station, entre parenthèses, les distingue dans
    /// les annonces et surtout dans les statistiques (comptées par nom).
    /// </summary>
    private static string GatewayName(string targetSystem, string? hostSystem) =>
        string.IsNullOrEmpty(hostSystem) ? $"{targetSystem} Gateway" : $"{targetSystem} Gateway ({hostSystem})";

    [GeneratedRegex(@"^(?<host>[a-z]+)_[a-z]+_jpstation$", RegexOptions.IgnoreCase)]
    private static partial Regex JumpStationKeyRegex();

    /// <summary>Nombre de lieux chargés depuis le global.ini (journal de démarrage).</summary>
    public static int LiveLocationNameCount => LiveLocationNames.Count;

    public static string? ExtractShipName(string? rawId)
    {
        if (string.IsNullOrEmpty(rawId)) return rawId;
        var cleaned = InstanceSuffixLongRegex().Replace(rawId, "");
        return cleaned.Replace('_', ' ').Trim();
    }

    public static string NormalizeForAliasLookup(string rawId)
    {
        var s = Regex.Replace(rawId.ToLowerInvariant(), @"[_\-]+", " ");
        s = Regex.Replace(s, @"\s+", " ").Trim();
        // Retire un numéro d'instance aléatoire final (comme le fait déjà
        // HumanizeDestination pour le texte affiché) pour que deux
        // rencontres du même lieu générique partagent la même clé d'alias.
        return InstanceSuffixSpaceRegex().Replace(s, "");
    }

    private static string StripObjectContainerPrefix(string rawId) =>
        ObjectContainerPrefixRegex().Replace(rawId, "").Trim('_', ' ');

    /// <summary>
    /// Rend un identifiant de destination un peu plus prononçable à voix
    /// haute. Voir _humanize_destination (game_log_watcher.py) pour
    /// l'ordre de priorité complet (alias utilisateur, alias connu, point
    /// de saut, format OOC_..., repli générique).
    /// </summary>
    public static string? HumanizeDestination(string? rawId, IReadOnlyDictionary<string, string>? userAliases = null)
    {
        if (string.IsNullOrEmpty(rawId)) return rawId;

        var withoutOc = StripObjectContainerPrefix(rawId);
        var normalized = NormalizeKnownIdSynonyms(NormalizeForAliasLookup(withoutOc));

        if (userAliases is not null && userAliases.TryGetValue(normalized, out var custom) && !string.IsNullOrEmpty(custom))
            return custom;

        if (KnownLocationAliases.TryGetValue(normalized, out var alias))
            return alias;

        if (LiveLocationNames.TryGetValue(normalized, out var liveName))
            return liveName;

        if (HumanizeNumberedSite(normalized) is { } site)
            return site;

        var jumpMatch = JumpPointIdRegex().Match(withoutOc.ToLowerInvariant());
        if (jumpMatch.Success)
        {
            if (SystemNames.TryGetValue(jumpMatch.Groups["sys2"].Value, out var systemName))
                return GatewayName(systemName, SystemNames.GetValueOrDefault(jumpMatch.Groups["sys1"].Value));
            return "Endroit inconnu";
        }

        var oocMatch = OocLocationRegex().Match(withoutOc);
        if (oocMatch.Success)
            return $"{oocMatch.Groups["body"].Value} (système {oocMatch.Groups["system"].Value})";

        var cleaned = InstanceSuffixRegex().Replace(withoutOc, "");
        cleaned = MissionQtPrefixRegex().Replace(cleaned, "");
        return cleaned.Replace('_', ' ').Trim();
    }

    /// <summary>
    /// Clé normalisée d'un identifiant de destination brut, ou null s'il
    /// est vide, ambigu (partagé par plusieurs lieux), ou déjà aliasé par
    /// l'utilisateur.
    /// </summary>
    public static string? DestinationAliasKey(string? rawId, IReadOnlyDictionary<string, string>? userAliases = null)
    {
        if (string.IsNullOrEmpty(rawId)) return null;
        var withoutOc = StripObjectContainerPrefix(rawId);
        if (withoutOc.Length == 0) return null;
        var normalized = NormalizeKnownIdSynonyms(NormalizeForAliasLookup(withoutOc));
        if (AmbiguousSharedDestinationIds.Contains(normalized)) return null;
        if (userAliases is not null && userAliases.TryGetValue(normalized, out var existing) && !IsUneditedAlias(normalized, existing))
            return null;
        return normalized;
    }

    /// <summary>True si rawId ne correspond à aucun mécanisme de reconnaissance connu.</summary>
    public static bool DestinationIsUnresolved(string? rawId, IReadOnlyDictionary<string, string>? userAliases = null)
    {
        if (string.IsNullOrEmpty(rawId)) return false;
        var withoutOc = StripObjectContainerPrefix(rawId);
        if (withoutOc.Length == 0) return false;
        var normalized = NormalizeKnownIdSynonyms(NormalizeForAliasLookup(withoutOc));
        if (AmbiguousSharedDestinationIds.Contains(normalized)) return false;
        if (userAliases is not null && userAliases.TryGetValue(normalized, out var existing) && !IsUneditedAlias(normalized, existing))
            return false;
        if (KnownLocationAliases.ContainsKey(normalized)) return false;
        if (LiveLocationNames.ContainsKey(normalized)) return false;
        if (HumanizeNumberedSite(normalized) is not null) return false;

        var jumpMatch = JumpPointIdRegex().Match(withoutOc.ToLowerInvariant());
        if (jumpMatch.Success) return !SystemNames.ContainsKey(jumpMatch.Groups["sys2"].Value);

        if (OocLocationRegex().IsMatch(withoutOc)) return false;
        return true;
    }

    public static bool ObstructionLabelIsGenericGuess(string? obstructionLabel)
    {
        if (string.IsNullOrEmpty(obstructionLabel)) return false;
        var planetKey = Regex.Replace(obstructionLabel.Trim(), @"\s+", "").ToLowerInvariant();
        return StationByPlanet.ContainsKey(planetKey);
    }

    public static string? GuessPlanetStationFromStartLocation(string? startLocation)
    {
        if (string.IsNullOrEmpty(startLocation)) return null;
        var key = Regex.Replace(startLocation.Trim(), @"\s+", "").ToLowerInvariant();
        return LandingZoneToPlanet.TryGetValue(key, out var planet) && StationByPlanet.TryGetValue(planet, out var station)
            ? station : null;
    }

    /// <summary>
    /// Détermine le meilleur nom à annoncer pour une destination. Voir
    /// _resolve_destination_label (game_log_watcher.py) pour le détail
    /// des priorités.
    /// </summary>
    public static string? ResolveDestinationLabel(
        string? rawDestination, string? obstructionLabel = null,
        IReadOnlyDictionary<string, string>? userAliases = null, string? startLocation = null)
    {
        var withoutOc = StripObjectContainerPrefix(rawDestination ?? "");
        var normalized = withoutOc.Length > 0 ? NormalizeKnownIdSynonyms(NormalizeForAliasLookup(withoutOc)) : "";

        if (AmbiguousSharedDestinationIds.Contains(normalized))
        {
            if (!string.IsNullOrEmpty(obstructionLabel))
            {
                var label = obstructionLabel.Trim();
                var planetKey = Regex.Replace(label, @"\s+", "").ToLowerInvariant();
                return StationByPlanet.TryGetValue(planetKey, out var station) ? station : label;
            }
            var guessed = GuessPlanetStationFromStartLocation(startLocation);
            return guessed ?? withoutOc.Replace('_', ' ').Trim();
        }

        if (!string.IsNullOrEmpty(obstructionLabel))
        {
            var label = obstructionLabel.Trim();
            var planetKey = Regex.Replace(label, @"\s+", "").ToLowerInvariant();
            if (StationByPlanet.TryGetValue(planetKey, out var station))
            {
                if (userAliases is not null && !string.IsNullOrEmpty(rawDestination) &&
                    userAliases.TryGetValue(normalized, out var custom) && !string.IsNullOrEmpty(custom))
                    return custom;
                // La planète n'est qu'un obstacle sur la route : si la
                // destination elle-même est déjà reconnue (ex. "Stanton3_Area18"
                // derrière ArcCorp), c'est elle qu'on annonce — la station
                // orbitale n'est qu'un repli pour un identifiant inconnu.
                // "NavPoint_Dynamic_…" est un point générique : la station reste plus parlante.
                if (!string.IsNullOrEmpty(rawDestination) && normalized != "navpoint dynamic" &&
                    !DestinationIsUnresolved(rawDestination, userAliases))
                    return HumanizeDestination(rawDestination, userAliases);
                return station;
            }
            return label;
        }
        return HumanizeDestination(rawDestination, userAliases);
    }
}
