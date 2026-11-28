namespace NovaVox.Core.Localization;

/// <summary>Titres/filtres de boîtes de dialogue fichier, invites InputDialog, libellés dynamiques de boutons (capture clavier/souris, en-têtes compacts), indices Gemini/Game.log, mise à jour, statut Vosk/Piper.</summary>
internal static class UiLocalizationDialogs
{
    public static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Entries =
        new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["fr"] = new Dictionary<string, string>
            {
                ["kb.capture.idle"] = "🎙 Détecter (appuyer sur la touche)",
                ["kb.capture.capturing"] = "⏳ Appuie sur une touche... (Échap ou recliquer pour annuler)",
                ["kb.mouseCapture.idle"] = "🖱 Détecter (cliquer)",
                ["kb.mouseCapture.capturing"] = "⏳ Clique avec la souris... (recliquer ici pour annuler)",
                ["inputdialog.ok"] = "OK",
                ["dialogs.synonymPrompt"] = "Texte mal entendu à associer à « {0} » :",
                ["dialogs.editSynonymPrompt"] = "Modifier le synonyme de « {0} » :",
                ["dialogs.extraStepDelayPrompt"] = "Délai avant cette étape (secondes) :",
                ["dialogs.newProfileNamePrompt"] = "Nom du nouveau profil :",
                ["dialogs.newProfileDefaultName"] = "Nouveau profil",
                ["dialogs.renameProfilePrompt"] = "Nouveau nom du profil :",
            },
            ["en"] = new Dictionary<string, string>
            {
                ["kb.capture.idle"] = "🎙 Detect (press the key)",
                ["kb.capture.capturing"] = "⏳ Press a key... (Esc or click again to cancel)",
                ["kb.mouseCapture.idle"] = "🖱 Detect (click)",
                ["kb.mouseCapture.capturing"] = "⏳ Click with the mouse... (click here again to cancel)",
                ["inputdialog.ok"] = "OK",
                ["dialogs.synonymPrompt"] = "Misheard text to associate with \"{0}\":",
                ["dialogs.editSynonymPrompt"] = "Edit the synonym for \"{0}\":",
                ["dialogs.extraStepDelayPrompt"] = "Delay before this step (seconds):",
                ["dialogs.newProfileNamePrompt"] = "Name of the new profile:",
                ["dialogs.newProfileDefaultName"] = "New profile",
                ["dialogs.renameProfilePrompt"] = "New name for the profile:",
            },
            ["nl"] = new Dictionary<string, string>
            {
                ["kb.capture.idle"] = "🎙 Detecteren (toets indrukken)",
                ["kb.capture.capturing"] = "⏳ Druk op een toets... (Esc of hier opnieuw klikken om te annuleren)",
                ["kb.mouseCapture.idle"] = "🖱 Detecteren (klikken)",
                ["kb.mouseCapture.capturing"] = "⏳ Klik met de muis... (hier opnieuw klikken om te annuleren)",
                ["inputdialog.ok"] = "OK",
                ["dialogs.synonymPrompt"] = "Verkeerd verstane tekst om te koppelen aan « {0} »:",
                ["dialogs.editSynonymPrompt"] = "Het synoniem van « {0} » bewerken:",
                ["dialogs.extraStepDelayPrompt"] = "Vertraging vóór deze stap (seconden):",
                ["dialogs.newProfileNamePrompt"] = "Naam van het nieuwe profiel:",
                ["dialogs.newProfileDefaultName"] = "Nieuw profiel",
                ["dialogs.renameProfilePrompt"] = "Nieuwe naam voor het profiel:",
            },
            ["es"] = new Dictionary<string, string>
            {
                ["kb.capture.idle"] = "🎙 Detectar (pulsa la tecla)",
                ["kb.capture.capturing"] = "⏳ Pulsa una tecla... (Esc o haz clic aquí otra vez para cancelar)",
                ["kb.mouseCapture.idle"] = "🖱 Detectar (clic)",
                ["kb.mouseCapture.capturing"] = "⏳ Haz clic con el ratón... (haz clic aquí otra vez para cancelar)",
                ["inputdialog.ok"] = "OK",
                ["dialogs.synonymPrompt"] = "Texto mal entendido para asociar con «{0}»:",
                ["dialogs.editSynonymPrompt"] = "Editar el sinónimo de «{0}»:",
                ["dialogs.extraStepDelayPrompt"] = "Retraso antes de este paso (segundos):",
                ["dialogs.newProfileNamePrompt"] = "Nombre del nuevo perfil:",
                ["dialogs.newProfileDefaultName"] = "Nuevo perfil",
                ["dialogs.renameProfilePrompt"] = "Nuevo nombre del perfil:",
            },
            ["it"] = new Dictionary<string, string>
            {
                ["kb.capture.idle"] = "🎙 Rileva (premi il tasto)",
                ["kb.capture.capturing"] = "⏳ Premi un tasto... (Esc o clicca di nuovo qui per annullare)",
                ["kb.mouseCapture.idle"] = "🖱 Rileva (clic)",
                ["kb.mouseCapture.capturing"] = "⏳ Clicca con il mouse... (clicca di nuovo qui per annullare)",
                ["inputdialog.ok"] = "OK",
                ["dialogs.synonymPrompt"] = "Testo mal sentito da associare a «{0}»:",
                ["dialogs.editSynonymPrompt"] = "Modifica il sinonimo di «{0}»:",
                ["dialogs.extraStepDelayPrompt"] = "Ritardo prima di questo passaggio (secondi):",
                ["dialogs.newProfileNamePrompt"] = "Nome del nuovo profilo:",
                ["dialogs.newProfileDefaultName"] = "Nuovo profilo",
                ["dialogs.renameProfilePrompt"] = "Nuovo nome del profilo:",
            },
            ["de"] = new Dictionary<string, string>
            {
                ["kb.capture.idle"] = "🎙 Erkennen (Taste drücken)",
                ["kb.capture.capturing"] = "⏳ Drücke eine Taste... (Esc oder hier erneut klicken, um abzubrechen)",
                ["kb.mouseCapture.idle"] = "🖱 Erkennen (klicken)",
                ["kb.mouseCapture.capturing"] = "⏳ Klicke mit der Maus... (hier erneut klicken, um abzubrechen)",
                ["inputdialog.ok"] = "OK",
                ["dialogs.synonymPrompt"] = "Falsch verstandener Text, der mit „{0}“ verknüpft werden soll:",
                ["dialogs.editSynonymPrompt"] = "Synonym von „{0}“ bearbeiten:",
                ["dialogs.extraStepDelayPrompt"] = "Verzögerung vor diesem Schritt (Sekunden):",
                ["dialogs.newProfileNamePrompt"] = "Name des neuen Profils:",
                ["dialogs.newProfileDefaultName"] = "Neues Profil",
                ["dialogs.renameProfilePrompt"] = "Neuer Name des Profils:",
            },
        };
}
