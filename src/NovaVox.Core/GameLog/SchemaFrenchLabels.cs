using System.Text.RegularExpressions;

namespace NovaVox.Core.GameLog;

/// <summary>Libellés/traductions des données de schémas (types d'objets, classes, statistiques, ressources, effets de qualité) dans les 6 langues de l'interface.</summary>
public static class SchemaFrenchLabels
{
    private const string DefaultLang = "fr";

    private static IReadOnlyDictionary<string, string> Table(IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> byLang, string? lang) =>
        byLang.TryGetValue(lang ?? "", out var dict) ? dict : byLang[DefaultLang];

    private static string Sentence(string key, string? lang) => Table(Sentences, lang).GetValueOrDefault(key, key);

    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> ItemTypesByLang = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
    {
        ["fr"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Light Armor"] = "Armure légère",
            ["Medium Armor"] = "Armure moyenne",
            ["Heavy Armor"] = "Armure lourde",
            ["Super Heavy Armor"] = "Armure super lourde",
            ["Flight Helmet"] = "Casque de vol",
            ["Racing Helmet"] = "Casque de course",
            ["Undersuit"] = "Combinaison",
            ["Flight Suit"] = "Combinaison de vol",
            ["Racing Flight Suit"] = "Combinaison de course",
            ["Light Backpack"] = "Sac à dos léger",
            ["Medium Backpack"] = "Sac à dos moyen",
            ["Heavy Backpack"] = "Sac à dos lourd",
            ["Ammo Carrier"] = "Porte-munitions",
            ["Heavy Utility"] = "Utilitaire lourd",
            ["Pistol"] = "Pistolet",
            ["Frag Pistol"] = "Pistolet à fragmentation",
            ["SMG"] = "Pistolet-mitrailleur",
            ["Rifle"] = "Fusil",
            ["Assault Rifle"] = "Fusil d'assaut",
            ["Sniper Rifle"] = "Fusil de précision",
            ["Shotgun"] = "Fusil à pompe",
            ["LMG"] = "Mitrailleuse légère",
            ["HMG"] = "Mitrailleuse lourde",
            ["Crossbow"] = "Arbalète",
            ["Magazine"] = "Chargeur",
            ["Battery"] = "Batterie",
            ["Ballistic Cannon"] = "Canon balistique",
            ["Ballistic Gatling"] = "Gatling balistique",
            ["Ballistic Repeater"] = "Répéteur balistique",
            ["Ballistic Scattergun"] = "Canon à dispersion balistique",
            ["Laser Cannon"] = "Canon laser",
            ["Laser Gatling"] = "Gatling laser",
            ["Laser Repeater"] = "Répéteur laser",
            ["Laser Scattergun"] = "Canon à dispersion laser",
            ["Plasma Scattergun"] = "Canon à dispersion plasma",
            ["Distortion Cannon"] = "Canon à distorsion",
            ["Distortion Repeater"] = "Répéteur à distorsion",
            ["Neutron Cannon"] = "Canon à neutrons",
            ["Neutron Repeater"] = "Répéteur à neutrons",
            ["Tachyon Cannon"] = "Canon à tachyons",
            ["Mass Driver Cannon"] = "Canon à accélération de masse",
            ["Cooler"] = "Refroidisseur",
            ["Power Plant"] = "Générateur",
            ["Shield Generator"] = "Générateur de bouclier",
            ["Quantum Drive"] = "Moteur quantique",
            ["Radar"] = "Radar",
            ["Mining Laser"] = "Laser de minage",
            ["Scraper Module"] = "Module de raclage",
            ["Tractor Beam"] = "Rayon tracteur",
        },
        ["en"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Light Armor"] = "Light Armor",
            ["Medium Armor"] = "Medium Armor",
            ["Heavy Armor"] = "Heavy Armor",
            ["Super Heavy Armor"] = "Super Heavy Armor",
            ["Flight Helmet"] = "Flight Helmet",
            ["Racing Helmet"] = "Racing Helmet",
            ["Undersuit"] = "Undersuit",
            ["Flight Suit"] = "Flight Suit",
            ["Racing Flight Suit"] = "Racing Flight Suit",
            ["Light Backpack"] = "Light Backpack",
            ["Medium Backpack"] = "Medium Backpack",
            ["Heavy Backpack"] = "Heavy Backpack",
            ["Ammo Carrier"] = "Ammo Carrier",
            ["Heavy Utility"] = "Heavy Utility",
            ["Pistol"] = "Pistol",
            ["Frag Pistol"] = "Frag Pistol",
            ["SMG"] = "SMG",
            ["Rifle"] = "Rifle",
            ["Assault Rifle"] = "Assault Rifle",
            ["Sniper Rifle"] = "Sniper Rifle",
            ["Shotgun"] = "Shotgun",
            ["LMG"] = "LMG",
            ["HMG"] = "HMG",
            ["Crossbow"] = "Crossbow",
            ["Magazine"] = "Magazine",
            ["Battery"] = "Battery",
            ["Ballistic Cannon"] = "Ballistic Cannon",
            ["Ballistic Gatling"] = "Ballistic Gatling",
            ["Ballistic Repeater"] = "Ballistic Repeater",
            ["Ballistic Scattergun"] = "Ballistic Scattergun",
            ["Laser Cannon"] = "Laser Cannon",
            ["Laser Gatling"] = "Laser Gatling",
            ["Laser Repeater"] = "Laser Repeater",
            ["Laser Scattergun"] = "Laser Scattergun",
            ["Plasma Scattergun"] = "Plasma Scattergun",
            ["Distortion Cannon"] = "Distortion Cannon",
            ["Distortion Repeater"] = "Distortion Repeater",
            ["Neutron Cannon"] = "Neutron Cannon",
            ["Neutron Repeater"] = "Neutron Repeater",
            ["Tachyon Cannon"] = "Tachyon Cannon",
            ["Mass Driver Cannon"] = "Mass Driver Cannon",
            ["Cooler"] = "Cooler",
            ["Power Plant"] = "Power Plant",
            ["Shield Generator"] = "Shield Generator",
            ["Quantum Drive"] = "Quantum Drive",
            ["Radar"] = "Radar",
            ["Mining Laser"] = "Mining Laser",
            ["Scraper Module"] = "Scraper Module",
            ["Tractor Beam"] = "Tractor Beam",
        },
        ["nl"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Light Armor"] = "Lichte wapenrusting",
            ["Medium Armor"] = "Gemiddelde wapenrusting",
            ["Heavy Armor"] = "Zware wapenrusting",
            ["Super Heavy Armor"] = "Superzware wapenrusting",
            ["Flight Helmet"] = "Vlieghelm",
            ["Racing Helmet"] = "Racehelm",
            ["Undersuit"] = "Onderpak",
            ["Flight Suit"] = "Vliegpak",
            ["Racing Flight Suit"] = "Racevliegpak",
            ["Light Backpack"] = "Lichte rugzak",
            ["Medium Backpack"] = "Gemiddelde rugzak",
            ["Heavy Backpack"] = "Zware rugzak",
            ["Ammo Carrier"] = "Munitiedrager",
            ["Heavy Utility"] = "Zwaar hulpmiddel",
            ["Pistol"] = "Pistool",
            ["Frag Pistol"] = "Fragmentatiepistool",
            ["SMG"] = "Pistoolmitrailleur",
            ["Rifle"] = "Geweer",
            ["Assault Rifle"] = "Aanvalsgeweer",
            ["Sniper Rifle"] = "Sluipschuttersgeweer",
            ["Shotgun"] = "Jachtgeweer",
            ["LMG"] = "Licht mitrailleur",
            ["HMG"] = "Zwaar mitrailleur",
            ["Crossbow"] = "Kruisboog",
            ["Magazine"] = "Magazijn",
            ["Battery"] = "Batterij",
            ["Ballistic Cannon"] = "Ballistisch kanon",
            ["Ballistic Gatling"] = "Ballistische gatling",
            ["Ballistic Repeater"] = "Ballistische repeteerder",
            ["Ballistic Scattergun"] = "Ballistisch spreidkanon",
            ["Laser Cannon"] = "Laserkanon",
            ["Laser Gatling"] = "Lasergatling",
            ["Laser Repeater"] = "Laserrepeteerder",
            ["Laser Scattergun"] = "Laserspreidkanon",
            ["Plasma Scattergun"] = "Plasmaspreidkanon",
            ["Distortion Cannon"] = "Distortiekanon",
            ["Distortion Repeater"] = "Distortierepeteerder",
            ["Neutron Cannon"] = "Neutronenkanon",
            ["Neutron Repeater"] = "Neutronenrepeteerder",
            ["Tachyon Cannon"] = "Tachyonkanon",
            ["Mass Driver Cannon"] = "Massadrijfkanon",
            ["Cooler"] = "Koeler",
            ["Power Plant"] = "Generator",
            ["Shield Generator"] = "Schildgenerator",
            ["Quantum Drive"] = "Quantumaandrijving",
            ["Radar"] = "Radar",
            ["Mining Laser"] = "Mijnlaser",
            ["Scraper Module"] = "Schraapmodule",
            ["Tractor Beam"] = "Trekstraal",
        },
        ["es"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Light Armor"] = "Armadura ligera",
            ["Medium Armor"] = "Armadura media",
            ["Heavy Armor"] = "Armadura pesada",
            ["Super Heavy Armor"] = "Armadura superpesada",
            ["Flight Helmet"] = "Casco de vuelo",
            ["Racing Helmet"] = "Casco de carreras",
            ["Undersuit"] = "Traje interior",
            ["Flight Suit"] = "Traje de vuelo",
            ["Racing Flight Suit"] = "Traje de vuelo de carreras",
            ["Light Backpack"] = "Mochila ligera",
            ["Medium Backpack"] = "Mochila media",
            ["Heavy Backpack"] = "Mochila pesada",
            ["Ammo Carrier"] = "Portamuniciones",
            ["Heavy Utility"] = "Utilitario pesado",
            ["Pistol"] = "Pistola",
            ["Frag Pistol"] = "Pistola de fragmentación",
            ["SMG"] = "Subfusil",
            ["Rifle"] = "Rifle",
            ["Assault Rifle"] = "Rifle de asalto",
            ["Sniper Rifle"] = "Rifle de precisión",
            ["Shotgun"] = "Escopeta",
            ["LMG"] = "Ametralladora ligera",
            ["HMG"] = "Ametralladora pesada",
            ["Crossbow"] = "Ballesta",
            ["Magazine"] = "Cargador",
            ["Battery"] = "Batería",
            ["Ballistic Cannon"] = "Cañón balístico",
            ["Ballistic Gatling"] = "Gatling balístico",
            ["Ballistic Repeater"] = "Repetidor balístico",
            ["Ballistic Scattergun"] = "Escopeta de dispersión balística",
            ["Laser Cannon"] = "Cañón láser",
            ["Laser Gatling"] = "Gatling láser",
            ["Laser Repeater"] = "Repetidor láser",
            ["Laser Scattergun"] = "Escopeta de dispersión láser",
            ["Plasma Scattergun"] = "Escopeta de dispersión de plasma",
            ["Distortion Cannon"] = "Cañón de distorsión",
            ["Distortion Repeater"] = "Repetidor de distorsión",
            ["Neutron Cannon"] = "Cañón de neutrones",
            ["Neutron Repeater"] = "Repetidor de neutrones",
            ["Tachyon Cannon"] = "Cañón de taquiones",
            ["Mass Driver Cannon"] = "Cañón de aceleración de masa",
            ["Cooler"] = "Refrigerador",
            ["Power Plant"] = "Generador",
            ["Shield Generator"] = "Generador de escudo",
            ["Quantum Drive"] = "Motor cuántico",
            ["Radar"] = "Radar",
            ["Mining Laser"] = "Láser de minería",
            ["Scraper Module"] = "Módulo de raspado",
            ["Tractor Beam"] = "Rayo tractor",
        },
        ["it"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Light Armor"] = "Armatura leggera",
            ["Medium Armor"] = "Armatura media",
            ["Heavy Armor"] = "Armatura pesante",
            ["Super Heavy Armor"] = "Armatura superpesante",
            ["Flight Helmet"] = "Casco di volo",
            ["Racing Helmet"] = "Casco da corsa",
            ["Undersuit"] = "Sottotuta",
            ["Flight Suit"] = "Tuta di volo",
            ["Racing Flight Suit"] = "Tuta di volo da corsa",
            ["Light Backpack"] = "Zaino leggero",
            ["Medium Backpack"] = "Zaino medio",
            ["Heavy Backpack"] = "Zaino pesante",
            ["Ammo Carrier"] = "Portamunizioni",
            ["Heavy Utility"] = "Utility pesante",
            ["Pistol"] = "Pistola",
            ["Frag Pistol"] = "Pistola a frammentazione",
            ["SMG"] = "Mitra",
            ["Rifle"] = "Fucile",
            ["Assault Rifle"] = "Fucile d'assalto",
            ["Sniper Rifle"] = "Fucile di precisione",
            ["Shotgun"] = "Fucile a pompa",
            ["LMG"] = "Mitragliatrice leggera",
            ["HMG"] = "Mitragliatrice pesante",
            ["Crossbow"] = "Balestra",
            ["Magazine"] = "Caricatore",
            ["Battery"] = "Batteria",
            ["Ballistic Cannon"] = "Cannone balistico",
            ["Ballistic Gatling"] = "Gatling balistico",
            ["Ballistic Repeater"] = "Ripetitore balistico",
            ["Ballistic Scattergun"] = "Fucile a dispersione balistico",
            ["Laser Cannon"] = "Cannone laser",
            ["Laser Gatling"] = "Gatling laser",
            ["Laser Repeater"] = "Ripetitore laser",
            ["Laser Scattergun"] = "Fucile a dispersione laser",
            ["Plasma Scattergun"] = "Fucile a dispersione plasma",
            ["Distortion Cannon"] = "Cannone a distorsione",
            ["Distortion Repeater"] = "Ripetitore a distorsione",
            ["Neutron Cannon"] = "Cannone a neutroni",
            ["Neutron Repeater"] = "Ripetitore a neutroni",
            ["Tachyon Cannon"] = "Cannone a tachioni",
            ["Mass Driver Cannon"] = "Cannone ad accelerazione di massa",
            ["Cooler"] = "Raffreddatore",
            ["Power Plant"] = "Generatore",
            ["Shield Generator"] = "Generatore di scudo",
            ["Quantum Drive"] = "Motore quantico",
            ["Radar"] = "Radar",
            ["Mining Laser"] = "Laser di estrazione",
            ["Scraper Module"] = "Modulo di raschiatura",
            ["Tractor Beam"] = "Raggio traente",
        },
        ["de"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Light Armor"] = "Leichte Rüstung",
            ["Medium Armor"] = "Mittlere Rüstung",
            ["Heavy Armor"] = "Schwere Rüstung",
            ["Super Heavy Armor"] = "Superschwere Rüstung",
            ["Flight Helmet"] = "Flughelm",
            ["Racing Helmet"] = "Rennhelm",
            ["Undersuit"] = "Unteranzug",
            ["Flight Suit"] = "Fluganzug",
            ["Racing Flight Suit"] = "Rennfluganzug",
            ["Light Backpack"] = "Leichter Rucksack",
            ["Medium Backpack"] = "Mittlerer Rucksack",
            ["Heavy Backpack"] = "Schwerer Rucksack",
            ["Ammo Carrier"] = "Munitionsträger",
            ["Heavy Utility"] = "Schweres Hilfsmodul",
            ["Pistol"] = "Pistole",
            ["Frag Pistol"] = "Splitterpistole",
            ["SMG"] = "Maschinenpistole",
            ["Rifle"] = "Gewehr",
            ["Assault Rifle"] = "Sturmgewehr",
            ["Sniper Rifle"] = "Scharfschützengewehr",
            ["Shotgun"] = "Schrotflinte",
            ["LMG"] = "Leichtes Maschinengewehr",
            ["HMG"] = "Schweres Maschinengewehr",
            ["Crossbow"] = "Armbrust",
            ["Magazine"] = "Magazin",
            ["Battery"] = "Batterie",
            ["Ballistic Cannon"] = "Ballistische Kanone",
            ["Ballistic Gatling"] = "Ballistische Gatling",
            ["Ballistic Repeater"] = "Ballistischer Repetierer",
            ["Ballistic Scattergun"] = "Ballistische Streuwaffe",
            ["Laser Cannon"] = "Laserkanone",
            ["Laser Gatling"] = "Lasergatling",
            ["Laser Repeater"] = "Laserrepetierer",
            ["Laser Scattergun"] = "Laser-Streuwaffe",
            ["Plasma Scattergun"] = "Plasma-Streuwaffe",
            ["Distortion Cannon"] = "Verzerrungskanone",
            ["Distortion Repeater"] = "Verzerrungsrepetierer",
            ["Neutron Cannon"] = "Neutronenkanone",
            ["Neutron Repeater"] = "Neutronenrepetierer",
            ["Tachyon Cannon"] = "Tachyonenkanone",
            ["Mass Driver Cannon"] = "Massenbeschleunigerkanone",
            ["Cooler"] = "Kühler",
            ["Power Plant"] = "Generator",
            ["Shield Generator"] = "Schildgenerator",
            ["Quantum Drive"] = "Quantenantrieb",
            ["Radar"] = "Radar",
            ["Mining Laser"] = "Minenlaser",
            ["Scraper Module"] = "Schabmodul",
            ["Tractor Beam"] = "Traktorstrahl",
        },
    };

    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> ClassesByLang = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
    {
        ["fr"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Military"] = "Militaire",
            ["Civilian"] = "Civil",
            ["Industrial"] = "Industriel",
            ["Stealth"] = "Furtif",
            ["Competition"] = "Compétition",
            ["Ballistic"] = "Balistique",
            ["Electron"] = "Électron",
            ["Laser"] = "Laser",
            ["Energy (Laser)"] = "Énergie (laser)",
            ["Energy (Plasma)"] = "Énergie (plasma)",
            ["Energy (Electron)"] = "Énergie (électron)",
        },
        ["en"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Military"] = "Military",
            ["Civilian"] = "Civilian",
            ["Industrial"] = "Industrial",
            ["Stealth"] = "Stealth",
            ["Competition"] = "Competition",
            ["Ballistic"] = "Ballistic",
            ["Electron"] = "Electron",
            ["Laser"] = "Laser",
            ["Energy (Laser)"] = "Energy (Laser)",
            ["Energy (Plasma)"] = "Energy (Plasma)",
            ["Energy (Electron)"] = "Energy (Electron)",
        },
        ["nl"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Military"] = "Militair",
            ["Civilian"] = "Civiel",
            ["Industrial"] = "Industrieel",
            ["Stealth"] = "Stealth",
            ["Competition"] = "Competitie",
            ["Ballistic"] = "Ballistisch",
            ["Electron"] = "Elektron",
            ["Laser"] = "Laser",
            ["Energy (Laser)"] = "Energie (laser)",
            ["Energy (Plasma)"] = "Energie (plasma)",
            ["Energy (Electron)"] = "Energie (elektron)",
        },
        ["es"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Military"] = "Militar",
            ["Civilian"] = "Civil",
            ["Industrial"] = "Industrial",
            ["Stealth"] = "Furtivo",
            ["Competition"] = "Competición",
            ["Ballistic"] = "Balístico",
            ["Electron"] = "Electrón",
            ["Laser"] = "Láser",
            ["Energy (Laser)"] = "Energía (láser)",
            ["Energy (Plasma)"] = "Energía (plasma)",
            ["Energy (Electron)"] = "Energía (electrón)",
        },
        ["it"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Military"] = "Militare",
            ["Civilian"] = "Civile",
            ["Industrial"] = "Industriale",
            ["Stealth"] = "Furtivo",
            ["Competition"] = "Competizione",
            ["Ballistic"] = "Balistico",
            ["Electron"] = "Elettrone",
            ["Laser"] = "Laser",
            ["Energy (Laser)"] = "Energia (laser)",
            ["Energy (Plasma)"] = "Energia (plasma)",
            ["Energy (Electron)"] = "Energia (elettrone)",
        },
        ["de"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Military"] = "Militär",
            ["Civilian"] = "Zivil",
            ["Industrial"] = "Industrie",
            ["Stealth"] = "Tarnung",
            ["Competition"] = "Wettkampf",
            ["Ballistic"] = "Ballistisch",
            ["Electron"] = "Elektron",
            ["Laser"] = "Laser",
            ["Energy (Laser)"] = "Energie (Laser)",
            ["Energy (Plasma)"] = "Energie (Plasma)",
            ["Energy (Electron)"] = "Energie (Elektron)",
        },
    };

    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> StatLabelsByLang = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
    {
        ["fr"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Size"] = "Taille",
            ["Grade"] = "Grade",
            ["Class"] = "Classe",
            ["Effective Range"] = "Portée efficace",
            ["Rate Of Fire"] = "Cadence",
            ["Magazine Size"] = "Chargeur",
            ["Battery Size"] = "Batterie",
            ["Attachments"] = "Accessoires",
            ["Capacity"] = "Capacité",
            ["Carrying Capacity"] = "Capacité",
            ["Core Compatibility"] = "Compatibilité",
            ["Temp. Rating"] = "Température",
            ["Radiation Protection"] = "Protection radiations",
            ["Radiation Scrub Rate"] = "Élimination radiations",
            ["Optimal Range"] = "Portée optimale",
            ["Maximum Range"] = "Portée maximale",
            ["Mining Laser Power"] = "Puissance du laser",
            ["Extraction Laser Power"] = "Puissance d'extraction",
            ["Extraction Throughput"] = "Débit d'extraction",
            ["Module Slots"] = "Emplacements de modules",
            ["Resistance"] = "Résistance",
            ["Instability"] = "Instabilité",
            ["Laser Instability"] = "Instabilité du laser",
            ["Optimal Charge Window Size"] = "Fenêtre de charge optimale",
            ["Optimal Charge Window Rate"] = "Vitesse de la fenêtre de charge",
            ["Power Transfer"] = "Transfert de puissance",
            ["Collection Throughput"] = "Débit de collecte",
            ["Collection Point Radius"] = "Rayon de collecte",
        },
        ["en"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Size"] = "Size",
            ["Grade"] = "Grade",
            ["Class"] = "Class",
            ["Effective Range"] = "Effective Range",
            ["Rate Of Fire"] = "Rate of Fire",
            ["Magazine Size"] = "Magazine Size",
            ["Battery Size"] = "Battery Size",
            ["Attachments"] = "Attachments",
            ["Capacity"] = "Capacity",
            ["Carrying Capacity"] = "Carrying Capacity",
            ["Core Compatibility"] = "Core Compatibility",
            ["Temp. Rating"] = "Temp. Rating",
            ["Radiation Protection"] = "Radiation Protection",
            ["Radiation Scrub Rate"] = "Radiation Scrub Rate",
            ["Optimal Range"] = "Optimal Range",
            ["Maximum Range"] = "Maximum Range",
            ["Mining Laser Power"] = "Mining Laser Power",
            ["Extraction Laser Power"] = "Extraction Laser Power",
            ["Extraction Throughput"] = "Extraction Throughput",
            ["Module Slots"] = "Module Slots",
            ["Resistance"] = "Resistance",
            ["Instability"] = "Instability",
            ["Laser Instability"] = "Laser Instability",
            ["Optimal Charge Window Size"] = "Optimal Charge Window Size",
            ["Optimal Charge Window Rate"] = "Optimal Charge Window Rate",
            ["Power Transfer"] = "Power Transfer",
            ["Collection Throughput"] = "Collection Throughput",
            ["Collection Point Radius"] = "Collection Point Radius",
        },
        ["nl"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Size"] = "Grootte",
            ["Grade"] = "Niveau",
            ["Class"] = "Klasse",
            ["Effective Range"] = "Effectief bereik",
            ["Rate Of Fire"] = "Vuursnelheid",
            ["Magazine Size"] = "Magazijn",
            ["Battery Size"] = "Batterij",
            ["Attachments"] = "Accessoires",
            ["Capacity"] = "Capaciteit",
            ["Carrying Capacity"] = "Capaciteit",
            ["Core Compatibility"] = "Compatibiliteit",
            ["Temp. Rating"] = "Temperatuur",
            ["Radiation Protection"] = "Stralingsbescherming",
            ["Radiation Scrub Rate"] = "Stralingsverwijdering",
            ["Optimal Range"] = "Optimaal bereik",
            ["Maximum Range"] = "Maximaal bereik",
            ["Mining Laser Power"] = "Laservermogen",
            ["Extraction Laser Power"] = "Extractievermogen",
            ["Extraction Throughput"] = "Extractiedoorvoer",
            ["Module Slots"] = "Moduleplekken",
            ["Resistance"] = "Weerstand",
            ["Instability"] = "Instabiliteit",
            ["Laser Instability"] = "Laserinstabiliteit",
            ["Optimal Charge Window Size"] = "Optimaal laadvenster",
            ["Optimal Charge Window Rate"] = "Snelheid van het laadvenster",
            ["Power Transfer"] = "Energieoverdracht",
            ["Collection Throughput"] = "Verzameldoorvoer",
            ["Collection Point Radius"] = "Verzamelstraal",
        },
        ["es"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Size"] = "Tamaño",
            ["Grade"] = "Grado",
            ["Class"] = "Clase",
            ["Effective Range"] = "Alcance efectivo",
            ["Rate Of Fire"] = "Cadencia",
            ["Magazine Size"] = "Cargador",
            ["Battery Size"] = "Batería",
            ["Attachments"] = "Accesorios",
            ["Capacity"] = "Capacidad",
            ["Carrying Capacity"] = "Capacidad",
            ["Core Compatibility"] = "Compatibilidad",
            ["Temp. Rating"] = "Temperatura",
            ["Radiation Protection"] = "Protección contra radiación",
            ["Radiation Scrub Rate"] = "Eliminación de radiación",
            ["Optimal Range"] = "Alcance óptimo",
            ["Maximum Range"] = "Alcance máximo",
            ["Mining Laser Power"] = "Potencia del láser",
            ["Extraction Laser Power"] = "Potencia de extracción",
            ["Extraction Throughput"] = "Rendimiento de extracción",
            ["Module Slots"] = "Ranuras de módulos",
            ["Resistance"] = "Resistencia",
            ["Instability"] = "Inestabilidad",
            ["Laser Instability"] = "Inestabilidad del láser",
            ["Optimal Charge Window Size"] = "Ventana de carga óptima",
            ["Optimal Charge Window Rate"] = "Velocidad de la ventana de carga",
            ["Power Transfer"] = "Transferencia de energía",
            ["Collection Throughput"] = "Rendimiento de recolección",
            ["Collection Point Radius"] = "Radio de recolección",
        },
        ["it"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Size"] = "Taglia",
            ["Grade"] = "Grado",
            ["Class"] = "Classe",
            ["Effective Range"] = "Gittata effettiva",
            ["Rate Of Fire"] = "Cadenza di tiro",
            ["Magazine Size"] = "Caricatore",
            ["Battery Size"] = "Batteria",
            ["Attachments"] = "Accessori",
            ["Capacity"] = "Capacità",
            ["Carrying Capacity"] = "Capacità",
            ["Core Compatibility"] = "Compatibilità",
            ["Temp. Rating"] = "Temperatura",
            ["Radiation Protection"] = "Protezione dalle radiazioni",
            ["Radiation Scrub Rate"] = "Eliminazione radiazioni",
            ["Optimal Range"] = "Gittata ottimale",
            ["Maximum Range"] = "Gittata massima",
            ["Mining Laser Power"] = "Potenza del laser",
            ["Extraction Laser Power"] = "Potenza di estrazione",
            ["Extraction Throughput"] = "Rendimento di estrazione",
            ["Module Slots"] = "Slot modulo",
            ["Resistance"] = "Resistenza",
            ["Instability"] = "Instabilità",
            ["Laser Instability"] = "Instabilità del laser",
            ["Optimal Charge Window Size"] = "Finestra di carica ottimale",
            ["Optimal Charge Window Rate"] = "Velocità della finestra di carica",
            ["Power Transfer"] = "Trasferimento di potenza",
            ["Collection Throughput"] = "Rendimento di raccolta",
            ["Collection Point Radius"] = "Raggio di raccolta",
        },
        ["de"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Size"] = "Größe",
            ["Grade"] = "Stufe",
            ["Class"] = "Klasse",
            ["Effective Range"] = "Effektive Reichweite",
            ["Rate Of Fire"] = "Feuerrate",
            ["Magazine Size"] = "Magazin",
            ["Battery Size"] = "Batterie",
            ["Attachments"] = "Zubehör",
            ["Capacity"] = "Kapazität",
            ["Carrying Capacity"] = "Kapazität",
            ["Core Compatibility"] = "Kompatibilität",
            ["Temp. Rating"] = "Temperatur",
            ["Radiation Protection"] = "Strahlenschutz",
            ["Radiation Scrub Rate"] = "Strahlungsbeseitigung",
            ["Optimal Range"] = "Optimale Reichweite",
            ["Maximum Range"] = "Maximale Reichweite",
            ["Mining Laser Power"] = "Laserleistung",
            ["Extraction Laser Power"] = "Extraktionsleistung",
            ["Extraction Throughput"] = "Extraktionsdurchsatz",
            ["Module Slots"] = "Modulplätze",
            ["Resistance"] = "Widerstand",
            ["Instability"] = "Instabilität",
            ["Laser Instability"] = "Laserinstabilität",
            ["Optimal Charge Window Size"] = "Optimales Ladefenster",
            ["Optimal Charge Window Rate"] = "Geschwindigkeit des Ladefensters",
            ["Power Transfer"] = "Energieübertragung",
            ["Collection Throughput"] = "Sammeldurchsatz",
            ["Collection Point Radius"] = "Sammelradius",
        },
    };

    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> CoreCompatibilitiesByLang = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
    {
        ["fr"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["All"] = "toutes les armures",
            ["Medium & Heavy"] = "armures moyennes et lourdes",
            ["Heavy"] = "armures lourdes",
        },
        ["en"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["All"] = "all armor types",
            ["Medium & Heavy"] = "medium and heavy armor",
            ["Heavy"] = "heavy armor",
        },
        ["nl"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["All"] = "alle wapenrustingen",
            ["Medium & Heavy"] = "gemiddelde en zware wapenrustingen",
            ["Heavy"] = "zware wapenrustingen",
        },
        ["es"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["All"] = "todas las armaduras",
            ["Medium & Heavy"] = "armaduras medias y pesadas",
            ["Heavy"] = "armaduras pesadas",
        },
        ["it"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["All"] = "tutte le armature",
            ["Medium & Heavy"] = "armature medie e pesanti",
            ["Heavy"] = "armature pesanti",
        },
        ["de"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["All"] = "alle Rüstungen",
            ["Medium & Heavy"] = "mittlere und schwere Rüstungen",
            ["Heavy"] = "schwere Rüstungen",
        },
    };

    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> AttachmentsByLang = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
    {
        ["fr"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Optics"] = "Optique",
            ["Barrel"] = "Canon",
            ["Underbarrel"] = "Sous le canon",
        },
        ["en"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Optics"] = "Optics",
            ["Barrel"] = "Barrel",
            ["Underbarrel"] = "Underbarrel",
        },
        ["nl"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Optics"] = "Optiek",
            ["Barrel"] = "Loop",
            ["Underbarrel"] = "Onder de loop",
        },
        ["es"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Optics"] = "Óptica",
            ["Barrel"] = "Cañón",
            ["Underbarrel"] = "Bajo cañón",
        },
        ["it"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Optics"] = "Ottica",
            ["Barrel"] = "Canna",
            ["Underbarrel"] = "Sotto canna",
        },
        ["de"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Optics"] = "Optik",
            ["Barrel"] = "Lauf",
            ["Underbarrel"] = "Unterlauf",
        },
    };

    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> ResourcesByLang = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
    {
        ["fr"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Aluminum"] = "Aluminium",
            ["Beryl"] = "Béryl",
            ["Copper"] = "Cuivre",
            ["Corundum"] = "Corindon",
            ["Gold"] = "Or",
            ["Iron"] = "Fer",
            ["Pressurized Ice"] = "Glace pressurisée",
            ["Saldynium (Ore)"] = "Saldynium (minerai)",
            ["Silicon"] = "Silicium",
            ["Tin"] = "Étain",
            ["Titanium"] = "Titane",
            ["Tungsten"] = "Tungstène",
            ["Yormandi Eye"] = "Œil de Yormandi",
        },
        ["en"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Aluminum"] = "Aluminum",
            ["Beryl"] = "Beryl",
            ["Copper"] = "Copper",
            ["Corundum"] = "Corundum",
            ["Gold"] = "Gold",
            ["Iron"] = "Iron",
            ["Pressurized Ice"] = "Pressurized Ice",
            ["Saldynium (Ore)"] = "Saldynium (Ore)",
            ["Silicon"] = "Silicon",
            ["Tin"] = "Tin",
            ["Titanium"] = "Titanium",
            ["Tungsten"] = "Tungsten",
            ["Yormandi Eye"] = "Yormandi Eye",
        },
        ["nl"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Aluminum"] = "Aluminium",
            ["Beryl"] = "Beril",
            ["Copper"] = "Koper",
            ["Corundum"] = "Korund",
            ["Gold"] = "Goud",
            ["Iron"] = "IJzer",
            ["Pressurized Ice"] = "Samengeperst ijs",
            ["Saldynium (Ore)"] = "Saldynium (erts)",
            ["Silicon"] = "Silicium",
            ["Tin"] = "Tin",
            ["Titanium"] = "Titanium",
            ["Tungsten"] = "Tungsten",
            ["Yormandi Eye"] = "Yormandi-oog",
        },
        ["es"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Aluminum"] = "Aluminio",
            ["Beryl"] = "Berilo",
            ["Copper"] = "Cobre",
            ["Corundum"] = "Corindón",
            ["Gold"] = "Oro",
            ["Iron"] = "Hierro",
            ["Pressurized Ice"] = "Hielo presurizado",
            ["Saldynium (Ore)"] = "Saldynium (mineral)",
            ["Silicon"] = "Silicio",
            ["Tin"] = "Estaño",
            ["Titanium"] = "Titanio",
            ["Tungsten"] = "Tungsteno",
            ["Yormandi Eye"] = "Ojo de Yormandi",
        },
        ["it"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Aluminum"] = "Alluminio",
            ["Beryl"] = "Berillo",
            ["Copper"] = "Rame",
            ["Corundum"] = "Corindone",
            ["Gold"] = "Oro",
            ["Iron"] = "Ferro",
            ["Pressurized Ice"] = "Ghiaccio pressurizzato",
            ["Saldynium (Ore)"] = "Saldynium (minerale)",
            ["Silicon"] = "Silicio",
            ["Tin"] = "Stagno",
            ["Titanium"] = "Titanio",
            ["Tungsten"] = "Tungsteno",
            ["Yormandi Eye"] = "Occhio di Yormandi",
        },
        ["de"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Aluminum"] = "Aluminium",
            ["Beryl"] = "Beryll",
            ["Copper"] = "Kupfer",
            ["Corundum"] = "Korund",
            ["Gold"] = "Gold",
            ["Iron"] = "Eisen",
            ["Pressurized Ice"] = "Druckeis",
            ["Saldynium (Ore)"] = "Saldynium (Erz)",
            ["Silicon"] = "Silizium",
            ["Tin"] = "Zinn",
            ["Titanium"] = "Titan",
            ["Tungsten"] = "Wolfram",
            ["Yormandi Eye"] = "Yormandi-Auge",
        },
    };

    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> QualityStatsByLang = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
    {
        ["fr"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Integrity"] = "Intégrité",
            ["Impact Force"] = "Force d'impact",
            ["Damage Mitigation"] = "Réduction des dégâts",
            ["Min Temp"] = "Temp. minimale supportée",
            ["Max Temp"] = "Temp. maximale supportée",
            ["Recoil Smoothness"] = "Fluidité du recul",
            ["Recoil Handling"] = "Maîtrise du recul",
            ["Recoil Kick"] = "Force du recul",
            ["Coolant Rating"] = "Refroidissement",
            ["Fire Rate"] = "Cadence de tir",
            ["Power Pips"] = "Points d'énergie",
            ["Max. Shield Strength"] = "Puissance max. du bouclier",
            ["Min. Assist Distance"] = "Distance d'assistance min.",
            ["Max. Assist Distance"] = "Distance d'assistance max.",
            ["Quantum Speed"] = "Vitesse quantique",
            ["Quantum Fuel Burn"] = "Consommation de carburant quantique",
            ["Laser Power"] = "Puissance du laser",
            ["Full Strength Dist."] = "Portée à pleine puissance",
            ["Max. Distance"] = "Portée max.",
            ["Beam Force"] = "Force du rayon",
            ["Max. Volume"] = "Volume max.",
            ["Radius"] = "Rayon",
            ["Speed"] = "Vitesse",
            ["Efficiency"] = "Efficacité",
            ["Radiation Dissipation"] = "Dissipation des radiations",
        },
        ["en"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Integrity"] = "Integrity",
            ["Impact Force"] = "Impact Force",
            ["Damage Mitigation"] = "Damage Mitigation",
            ["Min Temp"] = "Min Temp",
            ["Max Temp"] = "Max Temp",
            ["Recoil Smoothness"] = "Recoil Smoothness",
            ["Recoil Handling"] = "Recoil Handling",
            ["Recoil Kick"] = "Recoil Kick",
            ["Coolant Rating"] = "Coolant Rating",
            ["Fire Rate"] = "Fire Rate",
            ["Power Pips"] = "Power Pips",
            ["Max. Shield Strength"] = "Max. Shield Strength",
            ["Min. Assist Distance"] = "Min. Assist Distance",
            ["Max. Assist Distance"] = "Max. Assist Distance",
            ["Quantum Speed"] = "Quantum Speed",
            ["Quantum Fuel Burn"] = "Quantum Fuel Burn",
            ["Laser Power"] = "Laser Power",
            ["Full Strength Dist."] = "Full Strength Dist.",
            ["Max. Distance"] = "Max. Distance",
            ["Beam Force"] = "Beam Force",
            ["Max. Volume"] = "Max. Volume",
            ["Radius"] = "Radius",
            ["Speed"] = "Speed",
            ["Efficiency"] = "Efficiency",
            ["Radiation Dissipation"] = "Radiation Dissipation",
        },
        ["nl"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Integrity"] = "Integriteit",
            ["Impact Force"] = "Inslagkracht",
            ["Damage Mitigation"] = "Schadevermindering",
            ["Min Temp"] = "Min. draagbare temp.",
            ["Max Temp"] = "Max. draagbare temp.",
            ["Recoil Smoothness"] = "Terugslagvloeiendheid",
            ["Recoil Handling"] = "Terugslagcontrole",
            ["Recoil Kick"] = "Terugslagkracht",
            ["Coolant Rating"] = "Koeling",
            ["Fire Rate"] = "Vuursnelheid",
            ["Power Pips"] = "Energiepunten",
            ["Max. Shield Strength"] = "Max. schildkracht",
            ["Min. Assist Distance"] = "Min. hulpafstand",
            ["Max. Assist Distance"] = "Max. hulpafstand",
            ["Quantum Speed"] = "Quantumsnelheid",
            ["Quantum Fuel Burn"] = "Quantumbrandstofverbruik",
            ["Laser Power"] = "Laservermogen",
            ["Full Strength Dist."] = "Bereik op volle kracht",
            ["Max. Distance"] = "Max. afstand",
            ["Beam Force"] = "Straalkracht",
            ["Max. Volume"] = "Max. volume",
            ["Radius"] = "Straal",
            ["Speed"] = "Snelheid",
            ["Efficiency"] = "Efficiëntie",
            ["Radiation Dissipation"] = "Stralingsafvoer",
        },
        ["es"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Integrity"] = "Integridad",
            ["Impact Force"] = "Fuerza de impacto",
            ["Damage Mitigation"] = "Reducción de daño",
            ["Min Temp"] = "Temp. mínima soportada",
            ["Max Temp"] = "Temp. máxima soportada",
            ["Recoil Smoothness"] = "Suavidad del retroceso",
            ["Recoil Handling"] = "Control del retroceso",
            ["Recoil Kick"] = "Fuerza del retroceso",
            ["Coolant Rating"] = "Refrigeración",
            ["Fire Rate"] = "Cadencia de tiro",
            ["Power Pips"] = "Puntos de energía",
            ["Max. Shield Strength"] = "Potencia máx. del escudo",
            ["Min. Assist Distance"] = "Distancia de asistencia mín.",
            ["Max. Assist Distance"] = "Distancia de asistencia máx.",
            ["Quantum Speed"] = "Velocidad cuántica",
            ["Quantum Fuel Burn"] = "Consumo de combustible cuántico",
            ["Laser Power"] = "Potencia del láser",
            ["Full Strength Dist."] = "Alcance a plena potencia",
            ["Max. Distance"] = "Distancia máx.",
            ["Beam Force"] = "Fuerza del rayo",
            ["Max. Volume"] = "Volumen máx.",
            ["Radius"] = "Radio",
            ["Speed"] = "Velocidad",
            ["Efficiency"] = "Eficiencia",
            ["Radiation Dissipation"] = "Disipación de radiación",
        },
        ["it"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Integrity"] = "Integrità",
            ["Impact Force"] = "Forza d'impatto",
            ["Damage Mitigation"] = "Riduzione del danno",
            ["Min Temp"] = "Temp. minima supportata",
            ["Max Temp"] = "Temp. massima supportata",
            ["Recoil Smoothness"] = "Fluidità del rinculo",
            ["Recoil Handling"] = "Controllo del rinculo",
            ["Recoil Kick"] = "Forza del rinculo",
            ["Coolant Rating"] = "Raffreddamento",
            ["Fire Rate"] = "Cadenza di tiro",
            ["Power Pips"] = "Punti energia",
            ["Max. Shield Strength"] = "Potenza massima dello scudo",
            ["Min. Assist Distance"] = "Distanza di assistenza min.",
            ["Max. Assist Distance"] = "Distanza di assistenza max.",
            ["Quantum Speed"] = "Velocità quantica",
            ["Quantum Fuel Burn"] = "Consumo di carburante quantico",
            ["Laser Power"] = "Potenza del laser",
            ["Full Strength Dist."] = "Gittata a piena potenza",
            ["Max. Distance"] = "Distanza massima",
            ["Beam Force"] = "Forza del raggio",
            ["Max. Volume"] = "Volume massimo",
            ["Radius"] = "Raggio",
            ["Speed"] = "Velocità",
            ["Efficiency"] = "Efficienza",
            ["Radiation Dissipation"] = "Dissipazione delle radiazioni",
        },
        ["de"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Integrity"] = "Integrität",
            ["Impact Force"] = "Aufprallkraft",
            ["Damage Mitigation"] = "Schadensminderung",
            ["Min Temp"] = "Min. zulässige Temp.",
            ["Max Temp"] = "Max. zulässige Temp.",
            ["Recoil Smoothness"] = "Rückstoßlaufruhe",
            ["Recoil Handling"] = "Rückstoßkontrolle",
            ["Recoil Kick"] = "Rückstoßkraft",
            ["Coolant Rating"] = "Kühlung",
            ["Fire Rate"] = "Feuerrate",
            ["Power Pips"] = "Energiepunkte",
            ["Max. Shield Strength"] = "Max. Schildstärke",
            ["Min. Assist Distance"] = "Min. Hilfsabstand",
            ["Max. Assist Distance"] = "Max. Hilfsabstand",
            ["Quantum Speed"] = "Quantengeschwindigkeit",
            ["Quantum Fuel Burn"] = "Quantentreibstoffverbrauch",
            ["Laser Power"] = "Laserleistung",
            ["Full Strength Dist."] = "Reichweite bei voller Leistung",
            ["Max. Distance"] = "Max. Distanz",
            ["Beam Force"] = "Strahlkraft",
            ["Max. Volume"] = "Max. Volumen",
            ["Radius"] = "Radius",
            ["Speed"] = "Geschwindigkeit",
            ["Efficiency"] = "Effizienz",
            ["Radiation Dissipation"] = "Strahlungsabbau",
        },
    };

    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> GroupLabelsByLang = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
    {
        ["fr"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["group.temps"] = "Températures supportées",
            ["group.recoil"] = "Recul (fluidité, maîtrise, force)",
            ["group.assistDistance"] = "Distance d'assistance (min. et max.)",
        },
        ["en"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["group.temps"] = "Supported temperatures",
            ["group.recoil"] = "Recoil (smoothness, handling, kick)",
            ["group.assistDistance"] = "Assist distance (min. and max.)",
        },
        ["nl"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["group.temps"] = "Draagbare temperaturen",
            ["group.recoil"] = "Terugslag (vloeiendheid, controle, kracht)",
            ["group.assistDistance"] = "Hulpafstand (min. en max.)",
        },
        ["es"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["group.temps"] = "Temperaturas soportadas",
            ["group.recoil"] = "Retroceso (suavidad, control, fuerza)",
            ["group.assistDistance"] = "Distancia de asistencia (mín. y máx.)",
        },
        ["it"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["group.temps"] = "Temperature supportate",
            ["group.recoil"] = "Rinculo (fluidità, controllo, forza)",
            ["group.assistDistance"] = "Distanza di assistenza (min. e max.)",
        },
        ["de"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["group.temps"] = "Zulässige Temperaturen",
            ["group.recoil"] = "Rückstoß (Laufruhe, Kontrolle, Kraft)",
            ["group.assistDistance"] = "Hilfsabstand (min. und max.)",
        },
    };

    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Sentences = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
    {
        ["fr"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["rpmUnit"] = "coups/min",
            ["statSeparator"] = " : ",
            ["qualityNoEffect"] = "La qualité de « {0} » ne change rien à cet objet.",
            ["qualityMinRequiredInline"] = "\nQualité minimale exigée : {0}.",
            ["qualityColumnHeader"] = "Qualité",
            ["qualityTableTitle"] = "Qualité de « {0} » → effet sur l'objet fabriqué",
            ["qualityMinRequiredLine"] = "Qualité minimale exigée : {0}",
            ["bySteps"] = " par paliers : ",
            ["noEffectBelow"] = "\n{0} : aucun effet en dessous de {1}.",
            ["oreQualityColumn"] = "Qualité du minerai",
            ["countsAsColumn"] = "Compte comme",
            ["bandsIntro"] = "Le jeu range la qualité du minerai par tranches :",
            ["bandsExplain"] = "toute la tranche compte comme la qualité retenue.",
            ["qualityNoEffectShort"] = "qualité sans effet",
            ["minQualitySuffix"] = " (qualité ≥ {0})",
            ["startingAt"] = "(à partir de {0})",
        },
        ["en"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["rpmUnit"] = "rounds/min",
            ["statSeparator"] = ": ",
            ["qualityNoEffect"] = "The quality of \"{0}\" has no effect on this item.",
            ["qualityMinRequiredInline"] = "\nMinimum quality required: {0}.",
            ["qualityColumnHeader"] = "Quality",
            ["qualityTableTitle"] = "Quality of \"{0}\" → effect on the crafted item",
            ["qualityMinRequiredLine"] = "Minimum quality required: {0}",
            ["bySteps"] = " in steps: ",
            ["noEffectBelow"] = "\n{0}: no effect below {1}.",
            ["oreQualityColumn"] = "Ore quality",
            ["countsAsColumn"] = "Counts as",
            ["bandsIntro"] = "The game sorts ore quality into bands:",
            ["bandsExplain"] = "the whole band counts as the retained quality.",
            ["qualityNoEffectShort"] = "quality has no effect",
            ["minQualitySuffix"] = " (quality ≥ {0})",
            ["startingAt"] = "(starting at {0})",
        },
        ["nl"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["rpmUnit"] = "schoten/min",
            ["statSeparator"] = ": ",
            ["qualityNoEffect"] = "De kwaliteit van “{0}” verandert niets aan dit object.",
            ["qualityMinRequiredInline"] = "\nVereiste minimumkwaliteit: {0}.",
            ["qualityColumnHeader"] = "Kwaliteit",
            ["qualityTableTitle"] = "Kwaliteit van “{0}” → effect op het vervaardigde object",
            ["qualityMinRequiredLine"] = "Vereiste minimumkwaliteit: {0}",
            ["bySteps"] = " in stappen: ",
            ["noEffectBelow"] = "\n{0}: geen effect onder {1}.",
            ["oreQualityColumn"] = "Ertskwaliteit",
            ["countsAsColumn"] = "Telt als",
            ["bandsIntro"] = "Het spel verdeelt de ertskwaliteit in schijven:",
            ["bandsExplain"] = "de hele schijf telt als de vastgehouden kwaliteit.",
            ["qualityNoEffectShort"] = "kwaliteit heeft geen effect",
            ["minQualitySuffix"] = " (kwaliteit ≥ {0})",
            ["startingAt"] = "(vanaf {0})",
        },
        ["es"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["rpmUnit"] = "disparos/min",
            ["statSeparator"] = ": ",
            ["qualityNoEffect"] = "La calidad de «{0}» no cambia nada en este objeto.",
            ["qualityMinRequiredInline"] = "\nCalidad mínima requerida: {0}.",
            ["qualityColumnHeader"] = "Calidad",
            ["qualityTableTitle"] = "Calidad de «{0}» → efecto en el objeto fabricado",
            ["qualityMinRequiredLine"] = "Calidad mínima requerida: {0}",
            ["bySteps"] = " por tramos: ",
            ["noEffectBelow"] = "\n{0}: sin efecto por debajo de {1}.",
            ["oreQualityColumn"] = "Calidad del mineral",
            ["countsAsColumn"] = "Cuenta como",
            ["bandsIntro"] = "El juego clasifica la calidad del mineral en tramos:",
            ["bandsExplain"] = "todo el tramo cuenta como la calidad retenida.",
            ["qualityNoEffectShort"] = "la calidad no tiene efecto",
            ["minQualitySuffix"] = " (calidad ≥ {0})",
            ["startingAt"] = "(a partir de {0})",
        },
        ["it"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["rpmUnit"] = "colpi/min",
            ["statSeparator"] = ": ",
            ["qualityNoEffect"] = "La qualità di «{0}» non cambia nulla in questo oggetto.",
            ["qualityMinRequiredInline"] = "\nQualità minima richiesta: {0}.",
            ["qualityColumnHeader"] = "Qualità",
            ["qualityTableTitle"] = "Qualità di «{0}» → effetto sull'oggetto fabbricato",
            ["qualityMinRequiredLine"] = "Qualità minima richiesta: {0}",
            ["bySteps"] = " a scaglioni: ",
            ["noEffectBelow"] = "\n{0}: nessun effetto sotto {1}.",
            ["oreQualityColumn"] = "Qualità del minerale",
            ["countsAsColumn"] = "Conta come",
            ["bandsIntro"] = "Il gioco raggruppa la qualità del minerale in fasce:",
            ["bandsExplain"] = "tutta la fascia conta come la qualità considerata.",
            ["qualityNoEffectShort"] = "la qualità non ha effetto",
            ["minQualitySuffix"] = " (qualità ≥ {0})",
            ["startingAt"] = "(a partire da {0})",
        },
        ["de"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["rpmUnit"] = "Schüsse/Min",
            ["statSeparator"] = ": ",
            ["qualityNoEffect"] = "Die Qualität von „{0}“ ändert nichts an diesem Gegenstand.",
            ["qualityMinRequiredInline"] = "\nErforderliche Mindestqualität: {0}.",
            ["qualityColumnHeader"] = "Qualität",
            ["qualityTableTitle"] = "Qualität von „{0}“ → Auswirkung auf den hergestellten Gegenstand",
            ["qualityMinRequiredLine"] = "Erforderliche Mindestqualität: {0}",
            ["bySteps"] = " stufenweise: ",
            ["noEffectBelow"] = "\n{0}: keine Wirkung unter {1}.",
            ["oreQualityColumn"] = "Erzqualität",
            ["countsAsColumn"] = "Zählt als",
            ["bandsIntro"] = "Das Spiel ordnet die Erzqualität in Stufen ein:",
            ["bandsExplain"] = "die ganze Stufe zählt als die berücksichtigte Qualität.",
            ["qualityNoEffectShort"] = "Qualität ohne Wirkung",
            ["minQualitySuffix"] = " (Qualität ≥ {0})",
            ["startingAt"] = "(ab {0})",
        },
    };
    private static readonly Regex DecimalPoint = new(@"(\d)\.(\d)");
    private static readonly Regex AttachmentName = new(@"[A-Za-z]+");

    public static string ItemType(string itemType, string? lang = null) => Table(ItemTypesByLang, lang).GetValueOrDefault(itemType, itemType);

    public static string Class(string componentClass, string? lang = null) => Table(ClassesByLang, lang).GetValueOrDefault(componentClass, componentClass);

    public static string Stat(SchemaStat stat, string? lang = null)
    {
        var value = stat.Label switch
        {
            "Class" => Class(stat.Value, lang),
            "Core Compatibility" => Table(CoreCompatibilitiesByLang, lang).GetValueOrDefault(stat.Value, stat.Value),
            "Attachments" => AttachmentName.Replace(stat.Value, m => Table(AttachmentsByLang, lang).GetValueOrDefault(m.Value, m.Value)),
            "Rate Of Fire" => stat.Value.Replace("rpm", Sentence("rpmUnit", lang)),
            _ => stat.Value,
        };
        return $"{Table(StatLabelsByLang, lang).GetValueOrDefault(stat.Label, stat.Label)}{Sentence("statSeparator", lang)}{DecimalPoint.Replace(value, "$1,$2")}";
    }

    private static readonly System.Globalization.CultureInfo FrenchCulture = new("fr-FR");

    /// <summary>Nom d'un ingrédient dans la langue donnée (les minerais propres au jeu gardent leur nom en anglais si non traduits).</summary>
    public static string Resource(string name, string? lang = null) => Table(ResourcesByLang, lang).GetValueOrDefault(name, name);

    /// <summary>
    /// Recette d'un schéma en une ligne : « Fer 0,26 SCU · Glace pressurisée
    /// 0,16 SCU · Hadanite ×7 ». Un même ingrédient peut servir à plusieurs
    /// étapes de la recette (Fer 0,16 pour la coque + 0,10 pour la pompe) :
    /// les quantités sont additionnées, dans l'ordre de première apparition.
    /// Null si la recette est vide.
    /// </summary>
    public static string? Recipe(IReadOnlyList<SchemaIngredient>? ingredients, string? lang = null)
    {
        if (ingredients is not { Count: > 0 }) return null;
        var parts = ingredients
            .GroupBy(i => (i.Name, Unit: i.Unit.ToUpperInvariant()))
            .Select(g => (g.Key.Name, g.Key.Unit, Amount: g.Sum(i => i.Amount), MinQuality: g.Max(i => i.MinQuality)))
            .Select(i => (i.Unit == "SCU"
                ? $"{Resource(i.Name, lang)} {Math.Round(i.Amount, 3).ToString("0.###", FrenchCulture)} SCU"
                : $"{Resource(i.Name, lang)} ×{Math.Round(i.Amount, 3).ToString("0.###", FrenchCulture)}")
                + (i.MinQuality is > 1 ? string.Format(Sentence("minQualitySuffix", lang), i.MinQuality) : ""));
        return string.Join(" · ", parts);
    }

    /// <summary>Caractéristiques qui vont ensemble, affichées sous un seul nom quand elles ont le même effet (clé -> libellé par langue, voir GroupLabelsByLang).</summary>
    private static readonly (string[] Stats, string Key)[] QualityStatGroups =
    {
        (new[] { "Min Temp", "Max Temp" }, "group.temps"),
        (new[] { "Recoil Smoothness", "Recoil Handling", "Recoil Kick" }, "group.recoil"),
        (new[] { "Min. Assist Distance", "Max. Assist Distance" }, "group.assistDistance"),
    };

    /// <summary>
    /// Recette et effet de la qualité des ingrédients, une ligne par
    /// ingrédient (quantités additionnées), pour la fiche d'un schéma :
    /// <code>
    /// • Ouratite 0,03 SCU : Réduction des dégâts −10 % → +10 %
    /// • Savrilium 0,03 SCU : qualité sans effet
    /// </code>
    /// avec, en info-bulle, le détail qualité par qualité (voir QualityTable).
    /// Sans aucun effet de qualité pour tout le schéma, les lignes n'ont que
    /// l'ingrédient (l'en-tête de la fiche le dit une fois pour toutes).
    /// Null si la recette est vide.
    /// </summary>
    public static IReadOnlyList<SchemaRecipeLine>? RecipeLines(IReadOnlyList<SchemaIngredient>? ingredients, IReadOnlyList<SchemaQualityEffect>? effects, string? lang = null)
    {
        if (ingredients is not { Count: > 0 }) return null;
        var known = effects is { Count: > 0 };
        return ingredients
            .GroupBy(i => (i.Name, Unit: i.Unit.ToUpperInvariant()))
            .Select(g =>
            {
                var amount = Math.Round(g.Sum(i => i.Amount), 3).ToString("0.###", FrenchCulture);
                var line = g.Key.Unit == "SCU" ? $"{Resource(g.Key.Name, lang)} {amount} SCU" : $"{Resource(g.Key.Name, lang)} ×{amount}";
                var minQuality = g.Max(i => i.MinQuality);
                if (minQuality is > 1) line += string.Format(Sentence("minQualitySuffix", lang), minQuality);
                if (!known) return new SchemaRecipeLine("• " + line, null);
                var mine = effects!.Where(e => e.Ingredients.Contains(g.Key.Name, StringComparer.OrdinalIgnoreCase)).ToList();
                var bands = ResourceQualityBands.For(g.Key.Name);
                return new SchemaRecipeLine(
                    $"• {line}{Sentence("statSeparator", lang)}{(mine.Count == 0 ? Sentence("qualityNoEffectShort", lang) : DescribeEffects(mine, bands, lang))}",
                    QualityTable(g.Key.Name, mine, minQuality, bands, lang));
            })
            .ToList();
    }

    /// <summary>
    /// Tableau de l'effet de la qualité d'un ingrédient, de 0 à 1000 par pas
    /// de 100, une colonne par caractéristique (celles qui varient pareil
    /// regroupées), plus les paliers exacts des effets en points :
    /// <code>
    /// Qualité de l'Ouratite → effet sur l'objet
    /// Qualité   Réduction des dégâts
    ///       0   −10 %
    ///     100   −8 %
    /// </code>
    /// À afficher en police à chasse fixe (colonnes alignées).
    /// </summary>
    public static string QualityTable(string ingredient, IReadOnlyList<SchemaQualityEffect> effects, int? minQuality = null, IReadOnlyList<QualityBand>? bands = null, string? lang = null)
    {
        if (effects.Count > 0 && bands is { Count: > 0 }) return BandTable(ingredient, effects, minQuality, bands, lang);
        var name = Resource(ingredient, lang);
        if (effects.Count == 0)
            return string.Format(Sentence("qualityNoEffect", lang), name) + (minQuality is > 1 ? string.Format(Sentence("qualityMinRequiredInline", lang), minQuality) : "");

        // Colonnes : effets de même courbe regroupés sous un seul nom.
        var columns = new List<(string Label, SchemaQualityEffect Effect)>();
        foreach (var same in effects.GroupBy(CurveKey))
            columns.Add((GroupLabel(same.Select(e => e.Stat).Distinct().ToList(), lang), same.First()));

        var qualities = Enumerable.Range(0, 11).Select(i => i * 100).ToList();
        var rows = new List<string[]> { new[] { Sentence("qualityColumnHeader", lang) }.Concat(columns.Select(c => c.Label)).ToArray() };
        foreach (var q in qualities)
            rows.Add(new[] { q.ToString(FrenchCulture) }.Concat(columns.Select(c => Format(c.Effect, c.Effect.ValueAt(q)))).ToArray());
        var widths = Enumerable.Range(0, rows[0].Length).Select(c => rows.Max(r => r[c].Length)).ToArray();

        var lines = new List<string> { string.Format(Sentence("qualityTableTitle", lang), name) };
        if (minQuality is > 1) lines.Add(string.Format(Sentence("qualityMinRequiredLine", lang), minQuality));
        lines.Add("");
        foreach (var (row, index) in rows.Select((r, i) => (r, i)))
            lines.Add(string.Join("   ", row.Select((cell, c) => c == 0 && index > 0 ? cell.PadLeft(widths[c]) : cell.PadRight(widths[c]))).TrimEnd());
        foreach (var (label, effect) in columns.Where(c => c.Effect.Additive && c.Effect.Curve is { Count: > 1 }))
            lines.Add("\n" + label + Sentence("bySteps", lang) + string.Join(" · ",
                effect.Curve!.Select(seg => $"{seg[0]:0}–{seg[1]:0} : {Signed(seg[2])}")));
        foreach (var (label, effect) in columns.Where(c => !c.Effect.Additive))
            if (StartsAt(effect) is { } start) lines.Add(string.Format(Sentence("noEffectBelow", lang), label, start));
        return string.Join("\n", lines);
    }

    /// <summary>
    /// Tableau par tranche de qualité du jeu : la qualité du minerai, la valeur
    /// que le jeu retient pour toute la tranche, et l'effet qui en découle.
    /// </summary>
    private static string BandTable(string ingredient, IReadOnlyList<SchemaQualityEffect> effects, int? minQuality, IReadOnlyList<QualityBand> bands, string? lang)
    {
        var columns = effects.GroupBy(CurveKey)
            .Select(same => (Label: GroupLabel(same.Select(e => e.Stat).Distinct().ToList(), lang), Effect: same.First()))
            .ToList();
        var rows = new List<string[]> { new[] { Sentence("oreQualityColumn", lang), Sentence("countsAsColumn", lang) }.Concat(columns.Select(c => c.Label)).ToArray() };
        foreach (var band in bands)
        {
            if (minQuality is > 1 && band.End < minQuality) continue; // tranche refusée par la recette
            var range = band.Start == band.End ? $"{band.Start}" : $"{band.Start}–{band.End}";
            rows.Add(new[] { range, band.Value.ToString(FrenchCulture) }
                .Concat(columns.Select(c => Format(c.Effect, c.Effect.ValueAt(band.Value)))).ToArray());
        }
        var widths = Enumerable.Range(0, rows[0].Length).Select(c => rows.Max(r => r[c].Length)).ToArray();
        var lines = new List<string>
        {
            string.Format(Sentence("qualityTableTitle", lang), Resource(ingredient, lang)),
            Sentence("bandsIntro", lang),
            Sentence("bandsExplain", lang),
        };
        if (minQuality is > 1) lines.Add(string.Format(Sentence("qualityMinRequiredLine", lang), minQuality));
        lines.Add("");
        foreach (var row in rows)
            lines.Add(string.Join("   ", row.Select((cell, c) => cell.PadRight(widths[c]))).TrimEnd());
        return string.Join("\n", lines);
    }

    private static string CurveKey(SchemaQualityEffect e) =>
        e.Additive + "|" + (e.Curve is null ? $"{e.From}>{e.To}" : string.Join(";", e.Curve.Select(c => string.Join(",", c))));

    private static string GroupLabel(List<string> stats, string? lang)
    {
        var labels = new List<string>();
        foreach (var (group, key) in QualityStatGroups)
        {
            if (!group.All(stats.Contains)) continue;
            labels.Add(Table(GroupLabelsByLang, lang).GetValueOrDefault(key, key));
            stats.RemoveAll(group.Contains);
        }
        labels.InsertRange(0, stats.Select(st => Table(QualityStatsByLang, lang).GetValueOrDefault(st, st)));
        return string.Join(", ", labels);
    }

    private static string Format(SchemaQualityEffect e, double value) =>
        e.Additive ? Signed(value) : $"{Signed((value - 1) * 100)} %";

    private static string Signed(double value)
    {
        var rounded = Math.Round(value, 1);
        if (rounded == 0) return "0";
        var text = Math.Abs(rounded).ToString("0.#", FrenchCulture);
        return rounded > 0 ? "+" + text : "−" + text;
    }

    /// <summary>Qualité à partir de laquelle un effet multiplicatif commence (premier segment plat, ex. rien avant 500), sinon null.</summary>
    private static int? StartsAt(SchemaQualityEffect e) =>
        !e.Additive && e.Curve is { Count: > 1 } c && c[0][2] == c[0][3] && c[0][1] > 0 ? (int)c[0][1] : null;

    private static string DescribeEffects(List<SchemaQualityEffect> effects, IReadOnlyList<QualityBand>? bands, string? lang)
    {
        var parts = new List<string>();
        // Même plage de valeurs : regroupées (« Températures supportées −8,5 % → +20 % »).
        foreach (var byRange in effects.GroupBy(e => Range(e, bands, lang)))
            parts.Add($"{GroupLabel(byRange.Select(e => e.Stat).Distinct().ToList(), lang)} {byRange.Key}");
        return string.Join(" ; ", parts);
    }

    /// <summary>
    /// Plage de l'effet : de la plus basse à la plus haute qualité RETENUE par
    /// le jeu (tranches, voir ResourceQualityBands) — ex. Aslarite : 287 à 1000,
    /// donc −8,5 % → +20 % et non −20 % → +20 % (aucun minerai ne compte comme 0).
    /// Sans tranches connues, de 0 à 1000.
    /// </summary>
    private static string Range(SchemaQualityEffect e, IReadOnlyList<QualityBand>? bands, string? lang)
    {
        double lowQ = bands is { Count: > 0 } ? bands[0].Value : 0, highQ = bands is { Count: > 0 } ? bands[^1].Value : 1000;
        var low = e.ValueAt(lowQ);
        var high = e.ValueAt(highQ);
        return $"{Format(e, low)} → {Format(e, high)}"
            + (bands is null && StartsAt(e) is { } start ? " " + string.Format(Sentence("startingAt", lang), start) : "");
    }
}

/// <summary>Une ligne de recette affichée (« • Ouratite 0,03 SCU : ... ») et son info-bulle (effet qualité par qualité), null si sans objet.</summary>
public sealed record SchemaRecipeLine(string Text, string? ToolTip)
{
    public bool HasToolTip => !string.IsNullOrEmpty(ToolTip);
}
