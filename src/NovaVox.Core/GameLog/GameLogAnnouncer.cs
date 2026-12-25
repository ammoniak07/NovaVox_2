using System.Text.RegularExpressions;
using NovaVox.Core.Config;

namespace NovaVox.Core.GameLog;

/// <summary>
/// Résultat prêt à afficher/annoncer pour un GameLogEvent — port du corps
/// de Api._gamelog_announce (app.py), qui combine l'événement brut avec
/// les gabarits/alias/corrections personnalisés de l'utilisateur.
/// </summary>
public sealed record GameLogAnnouncement(
    string Key,
    string Text,
    string Emoji,
    /// <summary>Texte brut détecté dans le jeu, uniquement si différent du texte annoncé (correction de lecture appliquée) — affiché en plus dans le journal, jamais à la place.</summary>
    string? RawHudText,
    /// <summary>true si cet identifiant de destination vient d'être ajouté à AiConfig.GameLogDestinationAliases (première rencontre).</summary>
    bool IsNewDestinationAlias,
    string? DestinationAliasKey,
    /// <summary>true si ce texte HUD exact vient d'être ajouté à AiConfig.GameLogHudOverrides (première rencontre).</summary>
    bool IsNewHudOverride,
    string? HudOverrideKey,
    /// <summary>true si raw_id ne correspond à AUCUN mécanisme de résolution automatique connu (à signaler dans le journal).</summary>
    bool UnresolvedDestinationWarning,
    string? UnresolvedDestinationRawId,
    /// <summary>Nom de zone résolu (alias/HUD), uniquement pour un ZoneChange dont la zone a pu être identifiée — à afficher dans l'overlay (voir _overlay_set_zone côté Python : jamais écrasé par une zone inconnue).</summary>
    string? ResolvedZone = null,
    /// <summary>Juridiction extraite d'une notification HUD "JURIDICTION : {nom}" (ex. "Rough & Ready", "Aucune juridiction") — à afficher dans l'overlay, comme ResolvedZone.</summary>
    string? ResolvedJurisdiction = null,
    /// <summary>true si la notification HUD signale l'entrée en zone d'armistice, false si elle signale la sortie, null si la notification n'a rien à voir — à afficher dans l'overlay (jamais écrasé par un texte HUD sans rapport, comme ResolvedZone/ResolvedJurisdiction).</summary>
    bool? ResolvedArmistice = null,
    /// <summary>Nom du schéma extrait d'une notification HUD "Schémas reçu : {nom}", uniquement si cette notification vient d'être ajoutée à AiConfig.SchemasReceived (pas déjà présent) — à ajouter à la liste affichée (Réglages > 📐 Schémas).</summary>
    string? ReceivedSchemaName = null,
    /// <summary>Catégorie d'annonce (voir AnnouncementCategories) — permet de couper la lecture à voix haute par type d'annonce.</summary>
    string Category = AnnouncementCategories.OtherHud,
    /// <summary>Clé de gabarit de la notification HUD (ex. "Contrat accepté : {name}"), toujours renseignée pour une notification HUD — permet à l'interface de rattacher le texte exact (HudExactText) à sa ligne de correction.</summary>
    string? HudTemplateKey = null,
    /// <summary>Texte HUD exact (nettoyé) de cette notification — sert de clé à une correction pour cette notification précise (AiConfig.GameLogHudExactOverrides).</summary>
    string? HudExactText = null,
    /// <summary>true si une correction pour cette notification précise a été appliquée (plutôt que le gabarit commun).</summary>
    bool UsedExactHudOverride = false);

/// <summary>
/// Dernier nom de destination de saut quantique vu via la télémétrie
/// officielle du jeu (VehicleState.quantum_travel.destination.display_name),
/// avec l'instant (secondes Unix, comme GameLogEvent.Ts) où il a été vu —
/// voir GameLogAnnouncer.Build : sert à compléter un ID brut non reconnu du
/// Game.log pour la MÊME sélection de cible QT (le jeu loggue parfois un
/// EntityId interne côté Game.log, voir GameLogDestinations.DestinationIsUnresolved,
/// alors que la télémétrie donne toujours le vrai nom affiché au joueur).
/// </summary>
public readonly record struct TelemetryDestinationHint(string DisplayName, double ObservedAtUnixSeconds);

/// <summary>
/// Port de Api._gamelog_announce / _maybe_register_destination_alias /
/// _register_hud_text_seen (app.py) : décide quoi annoncer pour un
/// évènement Game.log, et enregistre au passage (dans AiConfig, à
/// persister par l'appelant) toute nouvelle destination/notification HUD
/// jamais rencontrée, prête à être personnalisée depuis les réglages.
/// </summary>
public static partial class GameLogAnnouncer
{
    /// <summary>
    /// Écart maximal (secondes, sur l'horodatage du Game.log) entre une
    /// sélection de cible QT et le dernier TelemetryDestinationHint reçu
    /// pour que celui-ci soit considéré comme LA MÊME sélection — voir
    /// BuildDestinationAnnouncement. Les deux évènements viennent de la
    /// même action du joueur et arrivent normalement à quelques dixièmes
    /// de seconde d'écart ; cette marge couvre un éventuel retard de
    /// lecture du Game.log ou de livraison de la trame de télémétrie sans
    /// risquer de réutiliser le nom d'une sélection précédente abandonnée.
    /// </summary>
    private const double TelemetryHintMaxAgeSeconds = 8.0;

    [GeneratedRegex(@"\s*:\s*$")]
    private static partial Regex TrailingColonRegex();

    [GeneratedRegex(@"\s*\n\s*")]
    private static partial Regex InternalNewlineRegex();

    /// <summary>Fin de phrase orpheline (" :", " par .") laissée par un nom vide — voir les notifications de contrat/calibration.</summary>
    [GeneratedRegex(@"(?:\s+par)?\s*[:.]?\s*$")]
    private static partial Regex EmptyCaptureLeftoverRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultiSpaceRegex();

    /// <summary>
    /// Notification HUD "JURIDICTION : {nom}" (ex. "Rough & Ready", "Aucune
    /// juridiction") — vue dans un vrai Game.log (30/09/2026) à chaque
    /// changement de zone d'autorité légale, indépendamment du nom de la
    /// station/zone elle-même (ex. Megumi Ravitaillement peut se trouver
    /// sous juridiction "Rough & Ready"). Toujours annoncée comme les
    /// autres notifications HUD ; en plus, sa valeur est extraite ici pour
    /// alimenter la ligne dédiée de l'overlay (voir ResolvedJurisdiction).
    /// </summary>
    [GeneratedRegex(@"^(?:JURIDICTION\s*:\s*(?<name>.+)|Entered (?<name>.+) Jurisdiction)$")]
    private static partial Regex JurisdictionRegex();

    /// <summary>
    /// Notifications HUD d'entrée/sortie de zone d'armistice (combat
    /// interdit) — vues dans un vrai Game.log (30/09/2026) : "VOUS ENTREZ
    /// EN ZONE D'ARMISTICE - COMBAT INTERDIT" / "VOUS QUITTEZ LA ZONE
    /// D'ARMISTICE - PRUDENCE EST MÈRE DE SÛRETÉ". Alimente une ligne
    /// dédiée de l'overlay (voir ResolvedArmistice), en plus de l'annonce
    /// HUD normale.
    /// </summary>
    [GeneratedRegex(@"^(?:VOUS ENTREZ EN ZONE D'ARMISTICE|Entering Armistice Zone)")]
    private static partial Regex ArmisticeEnteredRegex();

    [GeneratedRegex(@"^(?:VOUS QUITTEZ LA ZONE D'ARMISTICE|Leaving Armistice Zone)")]
    private static partial Regex ArmisticeLeftRegex();

    /// <summary>
    /// Marqueurs de mise en emphase du HUD ("&lt;EM4&gt;[SP]&lt;/EM4&gt;",
    /// "&lt;EM3&gt;[1000 xp]&lt;/EM3&gt;"...) accolés à la fin de beaucoup de
    /// notifications de contrat — toujours du bruit, jamais à lire à voix
    /// haute, et identiques d'une mission à l'autre : sans ce nettoyage,
    /// chaque mission finissait par une correction HUD manuelle rien que
    /// pour retirer ce même tag.
    /// </summary>
    [GeneratedRegex(@"<EM\d+>.*?</EM\d+>", RegexOptions.IgnoreCase)]
    private static partial Regex EmphasisTagRegex();

    /// <summary>Trouve les réservoirs "{xxx}" littéralement présents dans une clé de gabarit — voir RankMergeCandidate.</summary>
    [GeneratedRegex(@"\{[A-Za-z0-9_]+\}")]
    private static partial Regex PlaceholderRegex();

    /// <summary>
    /// Rapports de délit du HUD ("X a commis Y contre vous...") : seul le
    /// nom du joueur en tête de phrase change d'une rencontre à l'autre
    /// pour un même type de délit.
    /// </summary>
    [GeneratedRegex(@"^(?<name>\S+) (?:a commis|committed) (?<rest>.+)$")]
    private static partial Regex CrimeReportRegex();

    [GeneratedRegex(@"^(?:AMI AJOUTÉ !|Friend Added!?) (?<name>.+)$")]
    private static partial Regex FriendAddedRegex();

    // Build 12881860 (07/10/2026) : le jeu écrit ces notifications avec le
    // nom vide ("démarrée par .", "CONTRAT PARTAGÉ : :") — d'où (?<name>.*).
    [GeneratedRegex(@"^(?:Calibration du voyage quantique démarrée par|Quantum Travel Calibration Started By)\s*(?<name>.*?)\.?$")]
    private static partial Regex QuantumCalibrationStartedRegex();

    [GeneratedRegex(@"^(?:Calibration du voyage quantique terminée par|Quantum Travel Calibration Complete By)\s*(?<name>.*?)\.?$")]
    private static partial Regex QuantumCalibrationFinishedRegex();

    // Notifications d'objectif/contrat : un préfixe fixe toujours identique,
    // suivi du nom de la mission/l'objectif du moment — c'est CE nom qui
    // change à chaque nouvelle mission, jamais le préfixe. Sans regrouper
    // par préfixe, chaque mission crée une correction HUD séparée pour
    // toujours (voir HudTemplates ci-dessous).
    [GeneratedRegex(@"^(?:Nouvel objectif|New Objective)\s*:\s*(?<name>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex NewObjectiveRegex();

    [GeneratedRegex(@"^(?:Objectif terminé|Objective Complete)\s*:\s*(?<name>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex ObjectiveCompletedRegex();

    [GeneratedRegex(@"^(?:Objectif retiré|Objective Withdrawn)\s*:\s*(?<name>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex ObjectiveRemovedRegex();

    [GeneratedRegex(@"^(?:CONTRAT PARTAGÉ|Contract Shared)\s*:?\s*(?<name>.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex ContractSharedRegex();

    [GeneratedRegex(@"^(?:Contrat accepté|Contract Accepted)\s*:?\s*(?<name>.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex ContractAcceptedRegex();

    [GeneratedRegex(@"^(?:CONTRAT TERMINÉ|Contract Complete)\s*:?\s*(?<name>.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex ContractCompletedRegex();

    [GeneratedRegex(@"^(?:CONTRAT ÉCHOUÉ|Contract Failed)\s*:?\s*(?<name>.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex ContractFailedRegex();

    [GeneratedRegex(@"^Joined hangar queue\. Your place: (?<place>\d+)\. Max\. estimated wait: (?<wait>[\d.]+) s\.$")]
    private static partial Regex HangarQueueJoinedRegex();

    // Textes fixes du client anglais rattachés à leur équivalent français
    // (même correction de lecture pour les deux langues du jeu).
    [GeneratedRegex(@"^Entering Armistice Zone - Combat Prohibited$")]
    private static partial Regex EnglishArmisticeEnteredRegex();

    [GeneratedRegex(@"^Leaving Armistice Zone - Caution Advised$")]
    private static partial Regex EnglishArmisticeLeftRegex();

    [GeneratedRegex(@"^Restricted Area For your safety, you've been relocated\.$")]
    private static partial Regex EnglishRestrictedAreaRelocatedRegex();

    [GeneratedRegex(@"^Leaving Restricted Area$")]
    private static partial Regex EnglishLeavingRestrictedAreaRegex();

    [GeneratedRegex(@"^(?:CONTRAT DISPONIBLE|Contract Available)\s*:?\s*(?<name>.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex ContractAvailableRegex();

    [GeneratedRegex(@"^(?:ENTRÉE DU JOURNAL AJOUTÉE|Journal Entry Added)\s*:\s*(?<name>.+)$")]
    private static partial Regex JournalEntryAddedRegex();

    // Schéma de fabrication reçu (ex. "Schémas reçu : Ezra") : même principe
    // que les préfixes d'objectif/contrat ci-dessus — seul le nom du schéma
    // change d'une rencontre à l'autre, jamais le préfixe.
    [GeneratedRegex(@"^(?:Schémas reçu|Received Blueprint)\s*:\s*(?<name>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex SchemaReceivedRegex();

    // Canal de discussion d'un vaisseau ("CANAL 'Drake Cutter : Ammoniak'
    // rejoint.") : seul le nom du vaisseau change d'un vaisseau à l'autre —
    // le nom du pilote qui suit (généralement le joueur lui-même) n'a pas
    // d'intérêt à être annoncé et est donc purement ignoré ici (ni capturé,
    // ni reproduit dans le gabarit), plutôt que de faire partie d'un {name}
    // qui inclurait aussi bien le vaisseau que le pilote.
    [GeneratedRegex(@"^(?:CANAL '(?<name>.+) : [^']+' rejoint|You have joined channel '(?<name>.+) : [^']+')\.$")]
    private static partial Regex ShipChannelJoinedRegex();

    [GeneratedRegex(@"^(?:Vous avez quitté le CANAL|You have left the channel) '(?<name>.+) : [^']+'\.$")]
    private static partial Regex ShipChannelLeftRegex();

    [GeneratedRegex(@"^(?:Nouveau chef de groupe|New Party Leader)\s*:\s*(?<name>.+)$")]
    private static partial Regex NewGroupLeaderRegex();

    [GeneratedRegex(@"^(?:Un joueur a rejoint (?<name>.+) a rejoint le Groupe|(?:.+\s)?(?<name>\S+) has joined the party)\.$")]
    private static partial Regex PlayerJoinedGroupRegex();

    [GeneratedRegex(@"^(?:A quitté le groupe\s*:\s*(?<name>.+) a quitté le Groupe|(?:.+\s)?(?<name>\S+) has left the party\.?)$")]
    private static partial Regex PlayerLeftGroupRegex();

    // Rejoindre/quitter le canal d'un vaisseau EN PASSANT PAR un mouvement de
    // groupe ("Un joueur a rejoint Bistic a rejoint le CANAL 'RSI
    // Constellation Taurus : Tinou214'.") : contrairement à
    // ShipChannelJoinedRegex/ShipChannelLeftRegex (son propre vaisseau), TROIS
    // parties varient ici indépendamment — le membre qui bouge, le vaisseau,
    // et son pilote/propriétaire — d'où 3 réservoirs {member}/{ship}/{owner}
    // plutôt qu'un seul {name} (voir ExtractHudTemplate, qui gère
    // désormais un nombre quelconque de groupes nommés par motif).
    [GeneratedRegex(@"^(?:Un joueur a rejoint (?<member>.+) a rejoint le CANAL|(?:.+\s)?(?<member>\S+) has joined the channel) '(?<ship>.+) : (?<owner>[^']+)'\.$")]
    private static partial Regex PlayerJoinedShipChannelViaGroupRegex();

    [GeneratedRegex(@"^(?:A quitté le groupe\s*:\s*(?<member>.+) a quitté le CANAL|(?:.+\s)?(?<member>\S+) has left the channel) '(?<ship>.+) : (?<owner>[^']+)'\.?$")]
    private static partial Regex PlayerLeftShipChannelViaGroupRegex();

    [GeneratedRegex(@"^(?<name>.+) (?:! INVITATION À UN GROUPE REÇUE\s*:\s*Accepter l'invitation \?|Party Invite Received\s*:\s*Accept Invitation\?)$")]
    private static partial Regex GroupInviteReceivedRegex();

    [GeneratedRegex(@"^(?<name>.+) (?:Demande d'ami\s*:\s*Ajouter aux amis \?|Friend Request\s*:\s*Add to Friends\?)$")]
    private static partial Regex FriendRequestReceivedRegex();

    [GeneratedRegex(@"^(?<name>.+) (?:Invité au lobby\s*:\s*Accepter l'invitation \?|Invited To Lobby\s*:\s*Accept Invitation\?)$")]
    private static partial Regex LobbyInviteReceivedRegex();

    [GeneratedRegex(@"^(?:Groupe\s*:\s*(?<name>.+) s'est connecté|Party\s*:\s*(?<name>.+) connected)\.?$")]
    private static partial Regex GroupMemberConnectedRegex();

    [GeneratedRegex(@"^(?:Groupe\s*:\s*(?<name>.+) s'est déconnecté|Party\s*:\s*(?<name>.+) disconnected)\.?$")]
    private static partial Regex GroupMemberDisconnectedRegex();

    // Lancement de groupe dans l'univers persistant : deux notifications HUD
    // distinctes pour le même évènement, chacune avec le nom du chef qui
    // l'a initié à un endroit différent de la phrase.
    [GeneratedRegex(@"^(?:Initié par (?<name>.+) Lancement du groupe\s*:\s*Suivre le groupe dans l'univers persistant \?|Initiated by (?<name>.+) Party Launching\s*:\s*Join Party In PU\?)$")]
    private static partial Regex GroupLaunchFollowPromptRegex();

    [GeneratedRegex(@"^(?:Lancement du groupe Initié par le chef du parti|Party Launch Initiated by party leader) (?<name>.+)\.$")]
    private static partial Regex GroupLaunchInitiatedByLeaderRegex();

    // Transfert d'aUEC à un autre joueur ("Vous avez envoyé Droz64: 2,000,000
    // aUEC.") : le pseudo du destinataire ET le montant changent à chaque
    // transfert — deux réservoirs {name}/{montant} plutôt qu'un seul.
    [GeneratedRegex(@"^(?:Vous avez envoyé|(?:Transfer Sent\s*:?\s*)?You sent) (?<name>.+?)\s*:\s*(?<montant>[\d,]+) aUEC\.?(?:\s.*)?$")]
    private static partial Regex AuecSentRegex();

    // Notifications relevées dans les corrections d'un utilisateur (21/10/2026)
    // et dans le global.ini français : le lieu, le nombre, la partie du corps
    // ou la récompense changent à chaque fois, donc un gabarit plutôt qu'une
    // ligne par variante.
    [GeneratedRegex(@"^(?:Objectif échoué|Objective Failed)\s*:\s*(?<name>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex ObjectiveFailedRegex();

    /// <summary>Objectif de contrat "Mettez fin à {nom}" (bounty hunting) — vu dans un vrai Game.log, un nom de cible différent à chaque contrat sans ce gabarit créait une correction HUD séparée par cible.</summary>
    [GeneratedRegex(@"^Mettez fin à (?<name>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex TerminateTargetRegex();

    [GeneratedRegex(@"^Contrat retiré\s*:?\s*(?<name>.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex ContractWithdrawnRegex();

    [GeneratedRegex(@"^Récompense mise à jour\s*:?\s*(?<name>.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex RewardUpdatedRegex();

    [GeneratedRegex(@"^UN ORDRE DE TRAVAIL DE RAFFINERIE A ÉTÉ COMPLÉTÉ À (?<lieu>.+?)\.?$", RegexOptions.IgnoreCase)]
    private static partial Regex RefineryJobCompleteRegex();

    [GeneratedRegex(@"^(?<nombre>\d+) Ordres de travail de la raffinerie ont été achevés à (?<lieu>.+?)\.?$", RegexOptions.IgnoreCase)]
    private static partial Regex RefineryJobsCompleteRegex();

    /// <summary>"File d'attente : 1 Temps d'attente estimé : 100.000000" — l'attente est gardée en secondes entières (sans les ".000000" lus à voix haute).</summary>
    [GeneratedRegex(@"^File d'attente\s*:\s*(?<place>\d+)\s+Temps d'attente estimé\s*:\s*(?<attente>\d+)(?:\.\d+)?$", RegexOptions.IgnoreCase)]
    private static partial Regex GatewayQueueRegex();

    [GeneratedRegex(@"^BLESSURE (?<gravite>MINEURE|MODÉRÉE|GRAVE) DÉTECTÉE - (?<partie>.+?) - TRAITEMENT DE NIVEAU (?<niveau>\d) REQUIS$", RegexOptions.IgnoreCase)]
    private static partial Regex InjuryDetectedRegex();

    [GeneratedRegex(@"^Crime commis\s*:\s*(?<crime>.+?) contre (?<name>\S+)$", RegexOptions.IgnoreCase)]
    private static partial Regex CrimeCommittedAgainstRegex();

    [GeneratedRegex(@"^Crime commis\s*:\s*(?<crime>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex CrimeCommittedRegex();

    [GeneratedRegex(@"^Amende (?<montant>[\d,. ]+) UEC$", RegexOptions.IgnoreCase)]
    private static partial Regex FinePaidRegex();

    /// <summary>Récompense de palier (RSI Disc., Orison...) : titre puis "Vous avez été récompensé : ..." — titre et récompense changent à chaque palier.</summary>
    [GeneratedRegex(@"^(?<titre>.+?)\s+(?:Vous avez été récompensé|Vous avez obtenu|Vous avez reçu|You've been awarded)\s*:\s*(?<recompense>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex TierRewardRegex();

    /// <summary>Un membre du groupe lance un saut quantique vers le joueur (global.ini : notification_party_member_started_QT_to_you).</summary>
    [GeneratedRegex(@"^(?<name>.+?) Quantum dans votre direction\.?$", RegexOptions.IgnoreCase)]
    private static partial Regex PartyMemberQuantumToYouRegex();

    /// <summary>Instruction de touche "~action(groupe|action)" laissée telle quelle par le jeu — jamais lue à voix haute.</summary>
    [GeneratedRegex(@"\s*~action\([^)]*\)")]
    private static partial Regex ActionTokenRegex();

    /// <summary>Clé de traduction non résolue par le jeu ("@Badge_ORS_T1_Title").</summary>
    [GeneratedRegex(@"@(?<key>[A-Za-z][A-Za-z0-9_]*)")]
    private static partial Regex LocalizationKeyRegex();

    /// <summary>
    /// Motifs de texte HUD connus où une ou plusieurs parties variables (nom
    /// de joueur/pilote/ami/vaisseau, ou nom de mission/objectif) changent
    /// d'une rencontre à l'autre pour un même type de notification — essayés
    /// dans l'ordre par ExtractHudTemplate. Chaque groupe nommé du motif
    /// (autre que "rest", ci-dessous) devient un réservoir "{nomDuGroupe}"
    /// dans le texte annoncé, réintégré à chaque rencontre — un motif peut
    /// donc en définir plusieurs (voir PlayerJoinedShipChannelViaGroupRegex).
    /// Étendre la détection revient à ajouter une entrée ici, sans toucher
    /// au reste du mécanisme (BuildHudAnnouncement, MergeLegacyNameTemplateOverrides).
    /// </summary>
    private static readonly (Regex Pattern, Func<Match, string> BuildTemplateKey, string Category)[] HudTemplates =
    {
        // "rest" n'est PAS un réservoir substitué au moment de l'annonce : il
        // sert seulement ici à construire une clé de gabarit distincte par
        // type de délit (voir ExtractHudTemplate/NamedCaptures, qui l'ignore).
        (CrimeReportRegex(), m => $"{{name}} a commis {m.Groups["rest"].Value}", AnnouncementCategories.Crimes),
        (FriendAddedRegex(), _ => "AMI AJOUTÉ ! {name}", AnnouncementCategories.Invites),
        (QuantumCalibrationStartedRegex(), _ => "Calibration du voyage quantique démarrée par {name}.", AnnouncementCategories.Calibration),
        (QuantumCalibrationFinishedRegex(), _ => "Calibration du voyage quantique terminée par {name}.", AnnouncementCategories.Calibration),
        (JurisdictionRegex(), _ => "JURIDICTION : {name}", AnnouncementCategories.Jurisdiction),
        (NewObjectiveRegex(), _ => "Nouvel objectif : {name}", AnnouncementCategories.Objectives),
        (ObjectiveCompletedRegex(), _ => "Objectif terminé : {name}", AnnouncementCategories.Objectives),
        (ObjectiveRemovedRegex(), _ => "Objectif retiré : {name}", AnnouncementCategories.Objectives),
        (ObjectiveFailedRegex(), _ => "Objectif échoué : {name}", AnnouncementCategories.Objectives),
        (TerminateTargetRegex(), _ => "Supprimer {name}", AnnouncementCategories.Objectives),
        (ContractSharedRegex(), _ => "CONTRAT PARTAGÉ : {name}", AnnouncementCategories.Contracts),
        (ContractAcceptedRegex(), _ => "Contrat accepté : {name}", AnnouncementCategories.Contracts),
        (ContractCompletedRegex(), _ => "CONTRAT TERMINÉ : {name}", AnnouncementCategories.Contracts),
        (ContractFailedRegex(), _ => "CONTRAT ÉCHOUÉ : {name}", AnnouncementCategories.Contracts),
        (ContractAvailableRegex(), _ => "CONTRAT DISPONIBLE : {name}", AnnouncementCategories.Contracts),
        (ContractWithdrawnRegex(), _ => "Contrat retiré : {name}", AnnouncementCategories.Contracts),
        (RewardUpdatedRegex(), _ => "Récompense mise à jour : {name}", AnnouncementCategories.Contracts),
        (RefineryJobCompleteRegex(), _ => "UN ORDRE DE TRAVAIL DE RAFFINERIE A ÉTÉ COMPLÉTÉ À {lieu}", AnnouncementCategories.OtherHud),
        (RefineryJobsCompleteRegex(), _ => "{nombre} Ordres de travail de la raffinerie ont été achevés à {lieu}", AnnouncementCategories.OtherHud),
        (GatewayQueueRegex(), _ => "File d'attente : {place} Temps d'attente estimé : {attente}", AnnouncementCategories.Hangar),
        (InjuryDetectedRegex(), _ => "BLESSURE {gravite} DÉTECTÉE - {partie} - TRAITEMENT DE NIVEAU {niveau} REQUIS", AnnouncementCategories.OtherHud),
        (CrimeCommittedAgainstRegex(), _ => "Crime commis : {crime} contre {name}", AnnouncementCategories.Crimes),
        (CrimeCommittedRegex(), _ => "Crime commis : {crime}", AnnouncementCategories.Crimes),
        (FinePaidRegex(), _ => "Amende {montant} UEC", AnnouncementCategories.Crimes),
        (PartyMemberQuantumToYouRegex(), _ => "{name} Quantum dans votre direction.", AnnouncementCategories.Group),
        (TierRewardRegex(), _ => "{titre} Vous avez été récompensé : {recompense}", AnnouncementCategories.OtherHud),
        (HangarQueueJoinedRegex(), _ => "Joined hangar queue. Your place: {place}. Max. estimated wait: {wait} s.", AnnouncementCategories.Hangar),
        (EnglishArmisticeEnteredRegex(), _ => "VOUS ENTREZ EN ZONE D'ARMISTICE - COMBAT INTERDIT", AnnouncementCategories.Zones),
        (EnglishArmisticeLeftRegex(), _ => "VOUS QUITTEZ LA ZONE D'ARMISTICE - PRUDENCE EST MÈRE DE SÛRETÉ", AnnouncementCategories.Zones),
        (EnglishRestrictedAreaRelocatedRegex(), _ => "Zone interdite Pour votre sécurité, vous avez été relocalisé.", AnnouncementCategories.Zones),
        (EnglishLeavingRestrictedAreaRegex(), _ => "Sortie de la zone restreinte", AnnouncementCategories.Zones),
        (JournalEntryAddedRegex(), _ => "ENTRÉE DU JOURNAL AJOUTÉE : {name}", AnnouncementCategories.Journal),
        (SchemaReceivedRegex(), _ => "Schémas reçu : {name}", AnnouncementCategories.Schemas),
        (ShipChannelJoinedRegex(), _ => "CANAL '{name}' rejoint.", AnnouncementCategories.Ship),
        (ShipChannelLeftRegex(), _ => "Vous avez quitté le CANAL '{name}'.", AnnouncementCategories.Ship),
        (NewGroupLeaderRegex(), _ => "Nouveau chef de groupe : {name}", AnnouncementCategories.Group),
        (PlayerJoinedGroupRegex(), _ => "Un joueur a rejoint {name} a rejoint le Groupe.", AnnouncementCategories.Group),
        (PlayerLeftGroupRegex(), _ => "A quitté le groupe : {name} a quitté le Groupe", AnnouncementCategories.Group),
        (PlayerJoinedShipChannelViaGroupRegex(), _ => "Un joueur a rejoint {member} a rejoint le CANAL '{ship} : {owner}'.", AnnouncementCategories.Group),
        (PlayerLeftShipChannelViaGroupRegex(), _ => "A quitté le groupe : {member} a quitté le CANAL '{ship} : {owner}'", AnnouncementCategories.Group),
        (GroupInviteReceivedRegex(), _ => "{name} ! INVITATION À UN GROUPE REÇUE : Accepter l'invitation ?", AnnouncementCategories.Invites),
        (FriendRequestReceivedRegex(), _ => "{name} Demande d'ami: Ajouter aux amis ?", AnnouncementCategories.Invites),
        (LobbyInviteReceivedRegex(), _ => "{name} Invité au lobby: Accepter l'invitation ?", AnnouncementCategories.Invites),
        (GroupMemberConnectedRegex(), _ => "Groupe : {name} s'est connecté.", AnnouncementCategories.Group),
        (GroupMemberDisconnectedRegex(), _ => "Groupe : {name} s'est déconnecté.", AnnouncementCategories.Group),
        (GroupLaunchFollowPromptRegex(), _ => "Initié par {name} Lancement du groupe: Suivre le groupe dans l'univers persistant ?", AnnouncementCategories.Group),
        (GroupLaunchInitiatedByLeaderRegex(), _ => "Lancement du groupe Initié par le chef du parti {name}.", AnnouncementCategories.Group),
        (AuecSentRegex(), _ => "Vous avez envoyé {name}: {montant} aUEC", AnnouncementCategories.Transfers),
    };

    private static Dictionary<string, string> LiveHudKeys = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Clés du global.ini que le jeu envoie parfois non traduites ("@Badge_ORS_T1_Title") — voir IsLiveHudKey.</summary>
    public static bool IsLiveHudKey(string key) => key.Contains("Badge", StringComparison.OrdinalIgnoreCase);

    /// <summary>Textes du global.ini local (clé → texte) utilisés pour remplacer une clé "@xxx" restée brute dans une notification HUD.</summary>
    public static void RegisterLiveHudKeys(IReadOnlyDictionary<string, string> values)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (k, v) in values)
        {
            var key = k.EndsWith(",P", StringComparison.Ordinal) ? k[..^2] : k;
            var text = v.Replace("\\n", " ").Trim();
            if (text.Length > 0) dict[key] = text;
        }
        LiveHudKeys = dict;
    }

    /// <summary>Port de _clean_hud_notification_text.</summary>
    public static string CleanHudNotificationText(string? text)
    {
        text = (text ?? "").Trim();
        if (text.Length == 0) return "";
        text = EmphasisTagRegex().Replace(text, "");
        if (LiveHudKeys.Count > 0)
            text = LocalizationKeyRegex().Replace(text, m => LiveHudKeys.TryGetValue(m.Groups["key"].Value, out var v) ? v : m.Value);
        text = TrailingColonRegex().Replace(text, "");
        text = InternalNewlineRegex().Replace(text, " ");
        return MultiSpaceRegex().Replace(text, " ").Trim();
    }

    /// <summary>
    /// Construit l'annonce pour un évènement, ou null pour un évènement qui
    /// n'en produit pas (nickname_detected, watcher_started/error, texte
    /// HUD vide après nettoyage...). Mute directement les dictionnaires de
    /// <paramref name="config"/> lors d'une première rencontre — à
    /// l'appelant de persister la config si le résultat le signale.
    /// </summary>
    public static GameLogAnnouncement? Build(GameLogEvent evt, AiConfig config, TelemetryDestinationHint? telemetryHint = null) => evt.Type switch
    {
        // Le hint n'est passé qu'aux évènements de SÉLECTION de cible QT
        // (route_set/jump_start) : l'arrivée (ZoneChange) réutilise le même
        // ID brut pour la même destination (voir GameLogLineProcessor,
        // _lastRouteDestination) et profite donc déjà, sans rien de plus,
        // de l'alias que la sélection vient d'enregistrer ci-dessous.
        GameLogEventTypes.RouteSet => BuildDestinationAnnouncement(evt, config, "route_set", "route_set_no_dest", evt.Destination, isZone: false, telemetryHint),
        GameLogEventTypes.JumpStart => BuildDestinationAnnouncement(evt, config, "jump_start", "jump_start_no_dest", evt.Destination, isZone: false, telemetryHint),
        GameLogEventTypes.ZoneChange => BuildDestinationAnnouncement(evt, config, "zone_change", "zone_change_no_zone", evt.Zone, isZone: true),
        GameLogEventTypes.HudNotification => BuildHudAnnouncement(evt, config),
        _ => null,
    };

    private static GameLogAnnouncement? BuildDestinationAnnouncement(
        GameLogEvent evt, AiConfig config, string knownKey, string unknownKey, string? rawDestination, bool isZone,
        TelemetryDestinationHint? telemetryHint = null)
    {
        var resolved = GameLogDestinations.ResolveDestinationLabel(rawDestination, evt.ObstructionLabel, config.GameLogDestinationAliases, evt.StartLocation);

        // Pont télémétrie -> Game.log : le Game.log loggue parfois un
        // EntityId brut pour la cible QT choisie (voir
        // GameLogDestinations.DestinationIsUnresolved), alors que la
        // télémétrie officielle du jeu connaît toujours le vrai nom affiché
        // au joueur pour CETTE MÊME sélection (quelques dixièmes de seconde
        // d'écart). Si un hint récent est disponible, on l'utilise à la
        // place de l'ID brut ET on l'enregistre directement comme alias
        // fiable (pas comme "non reconnu" à renommer à la main).
        var resolvedByTelemetry = false;
        if (!isZone && string.IsNullOrEmpty(evt.ObstructionLabel) && telemetryHint is { } hint &&
            Math.Abs(evt.Ts - hint.ObservedAtUnixSeconds) <= TelemetryHintMaxAgeSeconds &&
            GameLogDestinations.DestinationIsUnresolved(rawDestination, config.GameLogDestinationAliases))
        {
            resolved = hint.DisplayName;
            resolvedByTelemetry = true;
        }

        // ResolveDestinationLabel retombe en dernier recours sur l'identifiant
        // brut "nettoyé" (ex. "990365450932") plutôt que de renvoyer null —
        // donc `resolved` non vide ne veut PAS dire "vraiment résolu" : sans
        // ce second contrôle, on annoncerait tel quel un identifiant
        // numérique illisible au lieu de retomber sur la phrase générique
        // (unknownKey). Même définition d'"non résolu" que
        // MaybeRegisterDestinationAlias ci-dessous (un obstructionLabel non
        // reconnu comme planète est déjà traité comme résolu : dans ce cas
        // ResolveDestinationLabel renvoie ce libellé tel quel, toujours un
        // texte lisible venant du jeu, jamais un ID brut).
        var trulyUnresolved = !resolvedByTelemetry
            && (string.IsNullOrEmpty(evt.ObstructionLabel) || GameLogDestinations.ObstructionLabelIsGenericGuess(evt.ObstructionLabel))
            && GameLogDestinations.DestinationIsUnresolved(rawDestination, config.GameLogDestinationAliases);

        var hasDest = !string.IsNullOrEmpty(resolved) && !trulyUnresolved;
        var key = hasDest ? knownKey : unknownKey;
        var args = hasDest
            ? new Dictionary<string, string> { [isZone ? "zone" : "dest"] = resolved! }
            : new Dictionary<string, string>();
        var text = GameLogPhraseCatalog.Format(key, config.GameLogPhrases, args);

        // Enregistrement dans "Alias de destinations" mis en suspens : avec la
        // 5.0, l'identifiant brut loggué (ex. "990365450932") n'est PAS stable
        // pour un même lieu réel — il change à chaque nouvelle sélection,
        // même vers exactement la même destination. Continuer à enregistrer
        // une entrée par ID rencontré créerait donc des milliers d'entrées
        // inutiles (une par trajet) au lieu d'un alias réutilisable une
        // bonne fois pour toutes. Le mécanisme reste en place (voir
        // MaybeRegisterDestinationAlias) pour être réactivé facilement si
        // CIG stabilise ces identifiants ou si un autre signal fiable
        // apparaît — seule l'écriture est coupée ici.
        bool isNewAlias = false; string? aliasKey = null; bool unresolvedWarning = false;

        return new GameLogAnnouncement(
            key, text, GameLogPhraseCatalog.Emoji.GetValueOrDefault(key, ""), RawHudText: null,
            IsNewDestinationAlias: isNewAlias, DestinationAliasKey: aliasKey,
            IsNewHudOverride: false, HudOverrideKey: null,
            UnresolvedDestinationWarning: unresolvedWarning, UnresolvedDestinationRawId: unresolvedWarning ? aliasKey : null,
            ResolvedZone: isZone && hasDest ? resolved : null,
            Category: isZone ? AnnouncementCategories.Arrival
                : knownKey == "jump_start" ? AnnouncementCategories.JumpStart
                : AnnouncementCategories.Route);
    }

    /// <summary>
    /// Port de _maybe_register_destination_alias — corrigé pour ne
    /// vraiment enregistrer une entrée personnelle QUE quand aucun
    /// mécanisme de résolution intégré (GameLogDestinations.KnownLocationAliases,
    /// point de saut, format OOC_...) ne sait déjà donner un nom correct.
    /// Le port initial ajoutait une entrée pour CHAQUE nouvelle destination
    /// croisée sans condition — y compris celles déjà parfaitement gérées
    /// d'origine — donc "Alias de destinations" grossissait sans arrêt même
    /// pour des lieux qui n'avaient besoin d'aucune correction (voir
    /// remontée utilisateur : "pourquoi l'app m'ajoute encore des noms").
    /// </summary>
    private static (bool IsNew, string? Key, bool UnresolvedWarning) MaybeRegisterDestinationAlias(
        string? rawId, string? currentName, string? obstructionLabel, AiConfig config)
    {
        if (!string.IsNullOrEmpty(obstructionLabel) && !GameLogDestinations.ObstructionLabelIsGenericGuess(obstructionLabel))
            return (false, null, false);

        // DestinationAliasKey ne renvoie null que si la clé est vide/ambiguë ou
        // déjà nommée à la main par l'utilisateur ailleurs — une entrée déjà
        // présente mais encore un simple placeholder (ID brut recopié tel
        // quel, voir IsUneditedAlias) donne quand même une clé ici, pour que
        // chaque nouvelle rencontre de cette destination non reconnue
        // continue de proposer sa résolution (notamment via la télémétrie),
        // pas seulement la toute première fois.
        var key = GameLogDestinations.DestinationAliasKey(rawId, config.GameLogDestinationAliases);
        if (key is null) return (false, null, false);

        var unresolvedWarning = GameLogDestinations.DestinationIsUnresolved(rawId, config.GameLogDestinationAliases);
        if (!unresolvedWarning) return (false, null, false);

        var isNew = !config.GameLogDestinationAliases.ContainsKey(key);
        config.GameLogDestinationAliases[key] = (currentName ?? "").Trim();
        return (isNew, key, unresolvedWarning);
    }

    /// <summary>Port de la branche hud_notification de _gamelog_announce + _register_hud_text_seen.</summary>
    private static GameLogAnnouncement? BuildHudAnnouncement(GameLogEvent evt, AiConfig config)
    {
        var rawText = CleanHudNotificationText(evt.Text);
        if (rawText.Length == 0) return null;

        if (SuppressDuplicateGroupConnectionChange(rawText, config)) return null;

        var (templateKey, captures, category) = ExtractHudTemplate(rawText);

        var isNew = false;
        if (!config.GameLogHudOverrides.ContainsKey(templateKey))
        {
            config.GameLogHudOverrides[templateKey] = templateKey;
            isNew = true;
        }

        // Une correction pour CETTE notification précise (texte exact) passe
        // avant le gabarit commun : ex. corriger la lecture d'un seul nom de
        // contrat sans changer celle de tous les autres contrats.
        var usedExact = rawText != templateKey
            && config.GameLogHudExactOverrides.TryGetValue(rawText, out var exact)
            && !string.IsNullOrWhiteSpace(exact);
        var spokenText = usedExact
            ? config.GameLogHudExactOverrides[rawText]
            : FillTemplate(config.GameLogHudOverrides.GetValueOrDefault(templateKey, templateKey), captures);
        spokenText = MultiSpaceRegex().Replace(ActionTokenRegex().Replace(spokenText, ""), " ").Trim();

        const string key = "hud_notification";
        var text = GameLogPhraseCatalog.Format(key, config.GameLogPhrases, new Dictionary<string, string> { ["text"] = spokenText });
        var rawHudTextForLog = spokenText != rawText ? rawText : null;

        var jurisdictionMatch = JurisdictionRegex().Match(rawText);
        var resolvedJurisdiction = jurisdictionMatch.Success ? jurisdictionMatch.Groups["name"].Value.Trim() : null;

        bool? resolvedArmistice = ArmisticeEnteredRegex().IsMatch(rawText) ? true
            : ArmisticeLeftRegex().IsMatch(rawText) ? false
            : null;

        var newSchemaName = MaybeRegisterReceivedSchema(rawText, config);

        return new GameLogAnnouncement(
            key, text, GameLogPhraseCatalog.Emoji.GetValueOrDefault(key, ""), RawHudText: rawHudTextForLog,
            IsNewDestinationAlias: false, DestinationAliasKey: null,
            IsNewHudOverride: isNew, HudOverrideKey: isNew ? templateKey : null,
            UnresolvedDestinationWarning: false, UnresolvedDestinationRawId: null,
            ResolvedJurisdiction: resolvedJurisdiction,
            ResolvedArmistice: resolvedArmistice,
            ReceivedSchemaName: newSchemaName,
            Category: category,
            HudTemplateKey: templateKey,
            HudExactText: rawText,
            UsedExactHudOverride: usedExact);
    }

    private static string FillTemplate(string template, IReadOnlyDictionary<string, string> captures)
    {
        var text = template;
        foreach (var (placeholder, value) in captures)
            text = text.Replace($"{{{placeholder}}}", value);
        if (captures.Count > 0 && captures.Values.All(string.IsNullOrWhiteSpace))
            text = EmptyCaptureLeftoverRegex().Replace(text, "");
        return text;
    }

    /// <summary>Clé de gabarit (ex. "Contrat accepté : {name}") d'un texte HUD exact, sans effet de bord.</summary>
    public static string HudTemplateKeyOf(string hudText) => ExtractHudTemplate(CleanHudNotificationText(hudText)).TemplateKey;

    /// <summary>
    /// Ce que NovaVox lirait pour la notification <paramref name="exampleText"/>
    /// avec la correction <paramref name="customText"/> (gabarit à réservoirs
    /// "{name}"... ou texte libre), sans rien modifier — utilisé par le bouton
    /// "▶ Écouter" des réglages. Sans exemple, les réservoirs restent tels quels.
    /// </summary>
    public static string PreviewHudText(string customText, string? exampleText)
    {
        if (string.IsNullOrWhiteSpace(exampleText)) return customText;
        var (_, captures, _) = ExtractHudTemplate(CleanHudNotificationText(exampleText));
        return FillTemplate(customText, captures);
    }

    /// <summary>
    /// Port du suivi anti-doublon pour "Groupe : {nom} s'est connecté" —
    /// vérifié en vrai Game.log (remontée utilisateur, 02/10/2026) : dès
    /// qu'UN membre du groupe rejoint/quitte, le jeu réémet une
    /// notification HUD "s'est connecté" pour TOUS les membres déjà connus
    /// comme connectés, pas seulement celui qui vient de bouger — observé
    /// par exemple avec 9 pseudos simultanément à 22:55:03, puis 8 des 9
    /// MÊMES pseudos (+ 2 nouveaux) de nouveau à 22:56:10, plus d'une
    /// minute plus tard (donc hors de portée d'un simple filtre anti-
    /// rafale à fenêtre glissante, voir
    /// GameLogLineProcessor.HudNotificationRepeatSuppressWindow, qui ne
    /// suffisait déjà pas pour un SEUL pseudo reconnecté deux fois à 13s
    /// d'écart). Une vraie déconnexion (évènement "s'est déconnecté")
    /// retire le pseudo du suivi pour réarmer sa prochaine "s'est
    /// connecté" normalement — mais n'est, elle, JAMAIS supprimée : pas de
    /// doublon constaté sur ce sens côté utilisateur, et un pseudo déjà
    /// connecté avant le démarrage de NovaVox (donc jamais vu "connecté"
    /// ici) doit quand même voir sa vraie déconnexion annoncée.
    /// Retourne true si l'annonce doit être supprimée (jamais pour un texte
    /// qui n'est ni "s'est connecté" ni "s'est déconnecté").
    /// </summary>
    private static bool SuppressDuplicateGroupConnectionChange(string rawText, AiConfig config)
    {
        var connected = GroupMemberConnectedRegex().Match(rawText);
        if (connected.Success)
        {
            var name = connected.Groups["name"].Value.Trim();
            if (name.Length == 0) return false;
            return !config.ConnectedGroupMembers.Add(name);
        }

        var disconnected = GroupMemberDisconnectedRegex().Match(rawText);
        if (disconnected.Success)
        {
            var name = disconnected.Groups["name"].Value.Trim();
            if (name.Length > 0) config.ConnectedGroupMembers.Remove(name);
        }

        return false;
    }

    /// <summary>
    /// Port de la détection "Schémas reçu : {nom}" (voir SchemaReceivedRegex) :
    /// ajoute le nom à AiConfig.SchemasReceived s'il n'y figure pas déjà
    /// (comparaison insensible à la casse), et ne renvoie ce nom que dans
    /// ce cas — l'appelant (MainWindow) l'ajoute alors à la liste affichée
    /// dans Réglages > 📐 Schémas sans attendre une réouverture du panneau.
    /// </summary>
    private static string? MaybeRegisterReceivedSchema(string rawText, AiConfig config)
    {
        var name = TryExtractReceivedSchemaName(rawText);
        if (name is null) return null;
        if (config.SchemasReceived.Any(s => string.Equals(s, name, StringComparison.OrdinalIgnoreCase))) return null;

        config.SchemasReceived.Add(name);
        config.SchemasUnseen.Add(name);
        return name;
    }

    /// <summary>
    /// Extrait le nom d'un texte HUD "Schémas reçu : {nom}", sans effet de
    /// bord (contrairement à MaybeRegisterReceivedSchema) — utilisé aussi
    /// par le scan rétroactif des archives Game.log (voir GameLogBackups),
    /// qui gère lui-même la fusion dans AiConfig.SchemasReceived une fois
    /// tous les fichiers parcourus.
    /// </summary>
    public static string? TryExtractReceivedSchemaName(string hudText)
    {
        var match = SchemaReceivedRegex().Match(hudText);
        if (!match.Success) return null;
        var name = match.Groups["name"].Value.Trim();
        // Clé brute ("@item_Name...") quand le global.ini installé n'a pas
        // encore le texte de cet objet : on garde le nom connu de la base.
        if (name.StartsWith('@')) name = SchemaDatabase.NameFromLocalizationKey(name) ?? name;
        return name.Length == 0 ? null : name;
    }

    /// <summary>
    /// Détecte une notification HUD d'entrée/sortie du canal de bord d'un
    /// vaisseau ("CANAL '{vaisseau} : {pilote}' rejoint." / "Vous avez
    /// quitté le CANAL '{vaisseau} : {pilote}'.") — émise quand LE JOUEUR
    /// LOCAL entre dans un vaisseau (le sien, ou celui d'un équipage en
    /// tant que passager/tourelleur) ou en sort (voir
    /// ShipChannelJoinedRegex/ShipChannelLeftRegex, déjà utilisés pour les
    /// annoncer à voix haute). Utilisé pour le suivi du temps passé par
    /// vaisseau (voir ShipTimeTracker), sans effet de bord — comme
    /// TryExtractReceivedSchemaName. La variante "via un mouvement de
    /// groupe" (PlayerJoinedShipChannelViaGroupRegex/PlayerLeftShipChannelViaGroupRegex)
    /// concerne un AUTRE membre du groupe qui bouge, pas le joueur local,
    /// et n'est donc volontairement pas prise en compte ici.
    /// </summary>
    public static (string ShipName, bool Entered)? TryExtractShipChannelEvent(string hudText)
    {
        var joined = ShipChannelJoinedRegex().Match(hudText);
        if (joined.Success)
        {
            var name = joined.Groups["name"].Value.Trim();
            return name.Length == 0 ? null : (name, true);
        }

        var left = ShipChannelLeftRegex().Match(hudText);
        if (left.Success)
        {
            var name = left.Groups["name"].Value.Trim();
            return name.Length == 0 ? null : (name, false);
        }

        return null;
    }

    /// <summary>
    /// Extrait le montant d'un texte HUD "Vous avez envoyé {pseudo} :
    /// {montant} aUEC" (voir AuecSentRegex), sans effet de bord — utilisé
    /// pour le total cumulé affiché dans le panneau "📊 Statistiques" (suivi
    /// en direct et scan rétroactif des archives, voir
    /// GameLogBackups.ScanForStats). Le montant du jeu utilise des virgules
    /// comme séparateurs de milliers ("2,000,000"), retirées avant
    /// conversion.
    /// </summary>
    public static double? TryExtractAuecSent(string hudText)
    {
        var match = AuecSentRegex().Match(hudText);
        if (!match.Success) return null;
        var digitsOnly = match.Groups["montant"].Value.Replace(",", "");
        return double.TryParse(digitsOnly, System.Globalization.CultureInfo.InvariantCulture, out var amount) ? amount : null;
    }

    /// <summary>
    /// Pseudo d'un membre du groupe du joueur local : un joueur qui rejoint
    /// le groupe ("Un joueur a rejoint {pseudo} a rejoint le Groupe.") ou un
    /// membre déjà présent ("Groupe : {pseudo} s'est connecté.", émis aussi
    /// pour chaque membre quand le joueur local rejoint un groupe existant).
    /// Ces notifications se répètent au sein d'une même session : l'appelant
    /// ne compte chaque pseudo qu'une fois par session de jeu.
    /// </summary>
    public static string? TryExtractGroupMember(string hudText)
    {
        var match = PlayerJoinedGroupRegex().Match(hudText);
        if (!match.Success) match = GroupMemberConnectedRegex().Match(hudText);
        if (!match.Success) return null;
        var name = match.Groups["name"].Value.Trim();
        return name.Length == 0 ? null : name;
    }

    /// <summary>
    /// Remplace la ou les parties variables détectées (nom de joueur/pilote/
    /// ami/vaisseau, ou nom de mission/objectif) dans un texte HUD connu
    /// (voir HudTemplates) par leurs réservoirs "{xxx}", pour qu'une seule
    /// correction de lecture couvre toutes les rencontres quelles que
    /// soient ces valeurs — donc une seule entrée "Nouvel objectif : {name}"
    /// pour TOUTES les missions plutôt qu'une par mission, ou une seule
    /// entrée à trois réservoirs pour "Un joueur a rejoint {member} a
    /// rejoint le CANAL '{ship} : {owner}'." quel que soit le membre, le
    /// vaisseau ou son propriétaire. Tout autre texte HUD n'a pas de motif
    /// reconnu et reste inchangé (clé = son propre texte, comme avant).
    /// </summary>
    private static (string TemplateKey, IReadOnlyDictionary<string, string> Captures, string Category) ExtractHudTemplate(string rawText)
    {
        foreach (var (pattern, buildTemplateKey, category) in HudTemplates)
        {
            var match = pattern.Match(rawText);
            if (match.Success) return (buildTemplateKey(match), NamedCaptures(match), category);
        }
        var fallbackCategory = ArmisticeEnteredRegex().IsMatch(rawText) || ArmisticeLeftRegex().IsMatch(rawText)
            ? AnnouncementCategories.Zones
            : AnnouncementCategories.OtherHud;
        return (rawText, new Dictionary<string, string>(), fallbackCategory);
    }

    /// <summary>
    /// Tous les groupes NOMMÉS d'un Match, sauf "rest" (CrimeReportRegex) qui
    /// sert seulement à construire une clé de gabarit distincte par type de
    /// délit — jamais un réservoir "{rest}" réellement présent dans le texte
    /// annoncé, donc jamais à substituer ici.
    /// </summary>
    private static Dictionary<string, string> NamedCaptures(Match match) =>
        match.Groups.Cast<Group>()
            .Where(g => g.Success && g.Name != "rest" && !int.TryParse(g.Name, out _))
            .ToDictionary(g => g.Name, g => g.Value);

    /// <summary>
    /// Fusionne dans <paramref name="overrides"/> (AiConfig.GameLogHudOverrides)
    /// toute correction HUD enregistrée sous une forme dépassée : soit
    /// avec des tags de mise en emphase du HUD toujours présents dans la
    /// clé (avant l'introduction du nettoyage EmphasisTagRegex — même
    /// texte de contrat à chaque fois, mais un tag bruit en plus qui
    /// suffisait à en faire une clé différente), soit avec un nom de
    /// joueur, de mission/objectif ou de vaisseau inclus dans la clé
    /// (avant le regroupement par gabarit "{name}...", voir HudTemplates).
    /// Appelée au chargement de la config (AiConfigStore.Load) pour
    /// nettoyer les doublons déjà accumulés, en plus d'empêcher
    /// BuildHudAnnouncement d'en recréer de nouveaux.
    ///
    /// Quand plusieurs entrées héritées se regroupent sous la même clé
    /// canonique — typiquement un texte personnalisé DIFFÉREMMENT pour
    /// chaque vaisseau ("Bienvenue à bord du Hull C.", "... du Corsair.")
    /// plutôt qu'un texte par défaut identique à la clé — une seule peut
    /// survivre comme personnalisation commune à toutes les rencontres
    /// futures. Choisit alors en priorité une valeur qui contient bien le
    /// réservoir {name} (donc capable de réintégrer le vaisseau/nom réel à
    /// chaque nouvelle rencontre) ; si aucune n'en contient, retombe sur la
    /// forme par défaut plutôt que de figer arbitrairement le texte d'un
    /// seul vaisseau pour tous les autres, ce qui annoncerait alors
    /// systématiquement le mauvais vaisseau.
    ///
    /// Retourne true si quelque chose a changé — l'appelant
    /// (AiConfigStore.Load) doit alors réécrire tout de suite
    /// ai_config.json, sinon le fichier sur disque resterait avec les
    /// anciennes entrées tant qu'aucun autre réglage n'a déclenché de
    /// sauvegarde.
    /// </summary>
    public static bool MergeLegacyNameTemplateOverrides(
        Dictionary<string, string> overrides,
        Dictionary<string, string>? exactOverrides = null,
        HashSet<string>? hidden = null)
    {
        var changed = false;
        foreach (var rawKey in overrides.Keys.ToList())
        {
            var cleanedRaw = CleanHudNotificationText(rawKey);
            var (templateKey, captures, _) = ExtractHudTemplate(cleanedRaw);
            if (templateKey == rawKey) continue;

            var rawValue = overrides[rawKey];
            var currentValue = overrides.GetValueOrDefault(templateKey, templateKey);
            var rawRank = RankMergeCandidate(rawValue, templateKey, rawKey, captures);
            // Ne remplace la valeur en place que par une STRICTEMENT meilleure
            // (voir RankMergeCandidate) — sinon, sur une entrée déjà présente
            // avec une meilleure valeur, rawValue perdrait pour de bonnes
            // raisons mais la clé ne serait alors jamais créée du tout côté
            // "premier candidat rencontré" : on l'insère donc quand même une
            // fois, au pire avec la forme par défaut (jamais avec une valeur
            // pire que le défaut).
            if (rawRank > RankMergeCandidate(currentValue, templateKey, templateKey, new Dictionary<string, string>()))
                overrides[templateKey] = rawValue;
            else if (!overrides.ContainsKey(templateKey))
                overrides[templateKey] = currentValue;

            // Une correction faite pour UNE rencontre précise (elle cite le
            // lieu, le nom...) n'est plus perdue : elle devient une correction
            // de cette notification précise (AiConfig.GameLogHudExactOverrides).
            var keptAsExact = false;
            if (rawRank == 0 && exactOverrides is not null && IsCustomized(rawValue, rawKey, cleanedRaw) && cleanedRaw != templateKey)
                keptAsExact = exactOverrides.TryAdd(cleanedRaw, rawValue);

            if (hidden is not null && hidden.Contains(rawKey))
            {
                hidden.Add(templateKey);
                if (keptAsExact) hidden.Add(cleanedRaw);
                if (rawKey != cleanedRaw || !keptAsExact) hidden.Remove(rawKey);
            }

            overrides.Remove(rawKey);
            changed = true;
        }
        return changed;
    }

    private static bool IsCustomized(string value, string rawKey, string cleanedRaw) =>
        value != rawKey && value != cleanedRaw && CleanHudNotificationText(value) != cleanedRaw;

    /// <summary>
    /// Départage plusieurs valeurs héritées candidates à devenir LA
    /// personnalisation commune d'une même clé canonique (voir
    /// MergeLegacyNameTemplateOverrides) : 2 = personnalisée ET réutilisable
    /// pour toute rencontre future — elle contient TOUS les réservoirs
    /// "{xxx}" de templateKey, ou bien elle ne cite aucun des noms propres à
    /// la rencontre d'origine (ex. "Vous rentrez dans la file d'attente,
    /// veuillez patienter") ; 1 = pas encore personnalisée (valeur = clé, le
    /// repli sûr par défaut) ; 0 = figée sur UNE seule rencontre passée (un
    /// vaisseau, un lieu, un joueur...) ou texte brut d'origine — jamais
    /// préférée à la valeur par défaut, puisqu'elle annoncerait à tort la
    /// même chose pour toutes les autres rencontres.
    /// </summary>
    private static int RankMergeCandidate(string value, string templateKey, string rawKey, IReadOnlyDictionary<string, string> captures)
    {
        if (value == templateKey) return 1;
        var placeholders = PlaceholderRegex().Matches(templateKey).Select(m => m.Value).Distinct().ToList();
        if (placeholders.Count > 0 && placeholders.All(value.Contains)) return 2;
        if (!IsCustomized(value, rawKey, CleanHudNotificationText(rawKey))) return 0;
        var captureWords = captures.Values
            .SelectMany(v => MultiSpaceRegex().Split(v))
            .Where(w => w.Length >= 3 || w.Any(char.IsDigit))
            .ToList();
        if (captures.Count == 0 && placeholders.Count > 0) return 0;
        return captureWords.Any(w => value.Contains(w, StringComparison.OrdinalIgnoreCase)) ? 0 : 2;
    }

    /// <summary>
    /// Nettoie en place (comparaison insensible à la casse pour la
    /// déduplication) les noms de AiConfig.SchemasReceived enregistrés
    /// AVANT que GameLogBackups.ScanForReceivedSchemas n'applique
    /// CleanHudNotificationText comme la détection en direct : un nom
    /// comme "Ezra &lt;EM3&gt;[1000 xp]&lt;/EM3&gt;" (balise d'emphase du
    /// HUD jamais retirée) restait affiché tel quel dans le panneau
    /// Réglages > 📐 Schémas, et surtout ne correspondait plus jamais à la
    /// clé propre de SchemaDatabase — le schéma apparaissait donc dans la
    /// liste mais sans fabricant ni description. Appelée au chargement de
    /// la config (AiConfigStore.Load), comme MergeLegacyNameTemplateOverrides
    /// ci-dessus ; retourne true si quelque chose a changé, pour que
    /// l'appelant persiste tout de suite.
    /// </summary>
    public static bool MigrateLegacySchemaNames(List<string> schemas)
    {
        var changed = false;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = schemas.Count - 1; i >= 0; i--)
        {
            var clean = CleanHudNotificationText(schemas[i]);
            if (clean.Length == 0 || !seen.Add(clean))
            {
                schemas.RemoveAt(i);
                changed = true;
                continue;
            }
            if (clean != schemas[i])
            {
                schemas[i] = clean;
                changed = true;
            }
        }
        return changed;
    }
}
