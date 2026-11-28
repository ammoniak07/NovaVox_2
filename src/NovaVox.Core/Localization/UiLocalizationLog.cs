namespace NovaVox.Core.Localization;

/// <summary>Messages dynamiques du journal système (AppendLog) et des MessageBox dans MainWindow.xaml.cs.</summary>
internal static class UiLocalizationLog
{
    public static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Entries =
        new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["fr"] = new Dictionary<string, string>
            {
                ["log.vosk.installed"] = "Modèle Vosk « {0} » installé.",
                ["log.vosk.installError"] = "[Erreur] Modèle Vosk « {0} » : {1}",
                ["log.vosk.uninstalled"] = "Modèle Vosk « {0} » désinstallé.",
                ["log.piper.engineInstalled"] = "Moteur Piper installé.",
                ["log.piper.engineInstallFailed"] = "[Erreur Piper] Échec de l'installation du moteur (voir détails ci-dessus).",
                ["log.piper.voiceDownloaded"] = "Voix Piper « {0} » téléchargée.",
                ["log.piper.voiceDownloadFailed"] = "[Erreur Piper] Téléchargement de la voix « {0} » échoué.",
                ["log.commands.created"] = "Commande créée.",
                ["log.commands.titleCreated"] = "Titre de groupe créé.",
            },
            ["en"] = new Dictionary<string, string>
            {
                ["log.vosk.installed"] = "Vosk model « {0} » installed.",
                ["log.vosk.installError"] = "[Error] Vosk model « {0} »: {1}",
                ["log.vosk.uninstalled"] = "Vosk model « {0} » uninstalled.",
                ["log.piper.engineInstalled"] = "Piper engine installed.",
                ["log.piper.engineInstallFailed"] = "[Piper error] Engine installation failed (see details above).",
                ["log.piper.voiceDownloaded"] = "Piper voice « {0} » downloaded.",
                ["log.piper.voiceDownloadFailed"] = "[Piper error] Download of voice « {0} » failed.",
                ["log.commands.created"] = "Command created.",
                ["log.commands.titleCreated"] = "Group title created.",
            },
            ["nl"] = new Dictionary<string, string>
            {
                ["log.vosk.installed"] = "Vosk-model « {0} » geïnstalleerd.",
                ["log.vosk.installError"] = "[Fout] Vosk-model « {0} »: {1}",
                ["log.vosk.uninstalled"] = "Vosk-model « {0} » verwijderd.",
                ["log.piper.engineInstalled"] = "Piper-motor geïnstalleerd.",
                ["log.piper.engineInstallFailed"] = "[Piper-fout] Installatie van de motor mislukt (zie details hierboven).",
                ["log.piper.voiceDownloaded"] = "Piper-stem « {0} » gedownload.",
                ["log.piper.voiceDownloadFailed"] = "[Piper-fout] Download van stem « {0} » mislukt.",
                ["log.commands.created"] = "Opdracht aangemaakt.",
                ["log.commands.titleCreated"] = "Groepstitel aangemaakt.",
            },
            ["es"] = new Dictionary<string, string>
            {
                ["log.vosk.installed"] = "Modelo Vosk « {0} » instalado.",
                ["log.vosk.installError"] = "[Error] Modelo Vosk « {0} »: {1}",
                ["log.vosk.uninstalled"] = "Modelo Vosk « {0} » desinstalado.",
                ["log.piper.engineInstalled"] = "Motor Piper instalado.",
                ["log.piper.engineInstallFailed"] = "[Error de Piper] Fallo al instalar el motor (ver detalles arriba).",
                ["log.piper.voiceDownloaded"] = "Voz Piper « {0} » descargada.",
                ["log.piper.voiceDownloadFailed"] = "[Error de Piper] Fallo al descargar la voz « {0} ».",
                ["log.commands.created"] = "Comando creado.",
                ["log.commands.titleCreated"] = "Título de grupo creado.",
            },
            ["it"] = new Dictionary<string, string>
            {
                ["log.vosk.installed"] = "Modello Vosk « {0} » installato.",
                ["log.vosk.installError"] = "[Errore] Modello Vosk « {0} »: {1}",
                ["log.vosk.uninstalled"] = "Modello Vosk « {0} » disinstallato.",
                ["log.piper.engineInstalled"] = "Motore Piper installato.",
                ["log.piper.engineInstallFailed"] = "[Errore Piper] Installazione del motore non riuscita (vedi dettagli sopra).",
                ["log.piper.voiceDownloaded"] = "Voce Piper « {0} » scaricata.",
                ["log.piper.voiceDownloadFailed"] = "[Errore Piper] Download della voce « {0} » non riuscito.",
                ["log.commands.created"] = "Comando creato.",
                ["log.commands.titleCreated"] = "Titolo di gruppo creato.",
            },
            ["de"] = new Dictionary<string, string>
            {
                ["log.vosk.installed"] = "Vosk-Modell „{0}“ installiert.",
                ["log.vosk.installError"] = "[Fehler] Vosk-Modell „{0}“: {1}",
                ["log.vosk.uninstalled"] = "Vosk-Modell „{0}“ deinstalliert.",
                ["log.piper.engineInstalled"] = "Piper-Engine installiert.",
                ["log.piper.engineInstallFailed"] = "[Piper-Fehler] Installation der Engine fehlgeschlagen (siehe Details oben).",
                ["log.piper.voiceDownloaded"] = "Piper-Stimme „{0}“ heruntergeladen.",
                ["log.piper.voiceDownloadFailed"] = "[Piper-Fehler] Download der Stimme „{0}“ fehlgeschlagen.",
                ["log.commands.created"] = "Befehl erstellt.",
                ["log.commands.titleCreated"] = "Gruppentitel erstellt.",
            },
        };
}
