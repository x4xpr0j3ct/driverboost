using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;

namespace PilotePlus.Services;

/// <summary>Textes de l'interface. La langue change sans redémarrer.</summary>
public sealed class Loc : INotifyPropertyChanged
{
    public static Loc Instance { get; } = new();
    public event PropertyChangedEventHandler? PropertyChanged;

    public static bool IsFrench { get; private set; } = true;
    public static CultureInfo Culture => CultureInfo.GetCultureInfo(IsFrench ? "fr-FR" : "en-US");
    public string this[string key] => T(key);

    public static string T(string key) => Texts.TryGetValue(key, out var t) ? (IsFrench ? t.Fr : t.En) : key;
    public static string T(string key, params object?[] args) => string.Format(Culture, T(key), args);
    /// <summary>Choisit entre « clé.one » et « clé.many ». En français, zéro s'écrit au singulier.</summary>
    public static string N(string key, int n) => T(key + (n == 1 || (n == 0 && IsFrench) ? ".one" : ".many"), n);

    public void SetLanguage(string language)
    {
        IsFrench = language == "auto" ? CultureInfo.InstalledUICulture.TwoLetterISOLanguageName == "fr" : language == "fr";
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(Binding.IndexerName));
    }

    public static IReadOnlyDictionary<string, (string Fr, string En)> Texts { get; } = new Dictionary<string, (string, string)>
    {
        ["app.demo"] = ("DÉMO", "DEMO"),
        ["nav.drivers"] = ("Pilotes", "Drivers"),
        ["nav.boost"] = ("Boost", "Boost"),
        ["nav.hardware"] = ("Infos PC", "PC info"),
        ["nav.backups"] = ("Sauvegardes", "Backups"),
        ["nav.settings"] = ("Réglages", "Settings"),

        ["btn.ok"] = ("OK", "OK"),
        ["btn.cancel"] = ("Annuler", "Cancel"),
        ["btn.scan"] = ("Analyser", "Scan"),
        ["btn.rescan"] = ("Relancer l'analyse", "Scan again"),
        ["btn.updateselected"] = ("Tout mettre à jour ({0})", "Update all ({0})"),
        ["btn.updatesome"] = ("Mettre à jour ({0})", "Update ({0})"),
        ["btn.updatenone"] = ("Mettre à jour", "Update"),
        ["btn.update"] = ("Mettre à jour", "Update"),
        ["btn.install"] = ("Installer", "Install"),
        ["btn.retry"] = ("Réessayer", "Retry"),
        ["btn.continue"] = ("Continuer quand même", "Continue anyway"),
        ["btn.restart"] = ("Redémarrer", "Restart"),
        ["btn.download"] = ("Télécharger", "Download"),
        ["btn.stop"] = ("Arrêter", "Stop"),

        ["idle.title"] = ("Vos pilotes sont-ils à jour ?", "Are your drivers up to date?"),
        ["idle.text"] = ("L'analyse compare vos périphériques à Windows Update et au catalogue PilotePlus.", "The scan checks your devices against Windows Update and the PilotePlus catalogue."),
        ["idle.last"] = ("Dernière analyse : {0}", "Last scan: {0}"),
        ["idle.never"] = ("Aucune analyse pour le moment", "No scan yet"),

        ["scan.title"] = ("Analyse en cours", "Scanning"),
        ["scan.devices"] = ("Lecture des périphériques…", "Reading devices…"),
        ["scan.catalog"] = ("Chargement du catalogue…", "Loading catalogue…"),
        ["scan.components"] = ("Recherche des composants de jeu…", "Checking game components…"),
        ["scan.online"] = ("Recherche sur Windows Update, cela peut prendre quelques minutes…", "Searching Windows Update, this can take a few minutes…"),

        ["sum.outdated.one"] = ("{0} pilote obsolète", "{0} outdated driver"),
        ["sum.outdated.many"] = ("{0} pilotes obsolètes", "{0} outdated drivers"),
        ["sum.components.one"] = ("{0} composant de jeu manquant", "{0} missing game component"),
        ["sum.components.many"] = ("{0} composants de jeu manquants", "{0} missing game components"),
        ["sum.and"] = (" et ", " and "),
        ["sum.ok"] = ("Tout est à jour", "Everything is up to date"),
        ["sum.unknown"] = ("Analyse incomplète", "Scan incomplete"),
        ["sum.progress"] = ("Mise à jour {0} sur {1}", "Update {0} of {1}"),
        ["sum.stopping"] = ("Arrêt après l'élément en cours…", "Stopping after the current item…"),
        ["sum.restorepoint"] = ("Création du point de restauration…", "Creating restore point…"),
        ["sum.reboot"] = ("Redémarrez le PC pour terminer l'installation.", "Restart your PC to finish installing."),
        ["search"] = ("Rechercher", "Search"),

        ["grp.outdated"] = ("Pilotes obsolètes", "Outdated drivers"),
        ["grp.problem"] = ("Périphériques en erreur, aucun pilote trouvé", "Devices with errors, no driver found"),
        ["grp.components"] = ("Composants de jeu", "Game components"),
        ["grp.optional"] = ("Mises à jour facultatives", "Optional updates"),
        ["grp.uptodate"] = ("À jour", "Up to date"),

        ["row.available"] = ("Disponible : {0}", "Available: {0}"),
        ["row.current"] = ("Installé : {0}", "Installed: {0}"),
        ["row.nodriver"] = ("Aucun pilote installé", "No driver installed"),
        ["row.error"] = ("Erreur Windows, code {0}", "Windows error, code {0}"),
        ["row.older"] = ("Plus ancien que la version installée", "Older than the installed version"),
        ["row.wu"] = ("Source : Windows Update", "Source: Windows Update"),
        ["row.catalog"] = ("Source : site du fabricant", "Source: manufacturer website"),
        ["row.vendor"] = ("Site du fabricant ({0})", "Manufacturer website ({0})"),
        ["row.ignore"] = ("Ignorer ce pilote", "Ignore this driver"),
        ["row.copyid"] = ("Copier l'identifiant matériel", "Copy hardware ID"),
        ["row.more"] = ("Plus d'options", "More options"),

        ["st.waiting"] = ("En attente", "Waiting"),
        ["st.Backup"] = ("Sauvegarde…", "Backing up…"),
        ["st.Download"] = ("Téléchargement…", "Downloading…"),
        ["st.Verify"] = ("Vérification…", "Verifying…"),
        ["st.Install"] = ("Installation…", "Installing…"),
        ["st.done"] = ("Installé", "Installed"),
        ["st.reboot"] = ("Redémarrage requis", "Restart required"),
        ["st.failed"] = ("Échec : {0}", "Failed: {0}"),

        ["warn.wu"] = ("Windows Update n'a pas répondu : des pilotes peuvent manquer. Vérifiez votre connexion et que le service Windows Update n'est pas désactivé.", "Windows Update did not respond, so some drivers may be missing. Check your connection and that the Windows Update service is not disabled."),
        ["warn.catalog"] = ("Catalogue en ligne inaccessible : la copie fournie avec le programme est utilisée.", "Online catalogue unavailable: using the copy shipped with the app."),
        ["err.scan"] = ("L'analyse a échoué", "The scan failed"),
        ["err.backup"] = ("la sauvegarde de l'ancien pilote a échoué, rien n'a été installé", "the current driver could not be backed up, nothing was installed"),
        ["err.signature"] = ("la signature du fichier n'est pas celle attendue", "the file signature is not the expected one"),
        ["err.exit"] = ("code de l'installateur", "installer code"),
        ["err.title"] = ("Une erreur est survenue", "Something went wrong"),

        ["dlg.norestore.title"] = ("Point de restauration impossible", "Restore point not created"),
        ["dlg.norestore.text"] = ("Windows n'a pas pu créer de point de restauration : la protection du système est peut-être désactivée. L'ancien pilote sera tout de même copié si cette option est active.", "Windows could not create a restore point: System Protection may be turned off. The current driver will still be backed up if that option is on."),
        ["dlg.reboot.title"] = ("Redémarrer maintenant ?", "Restart now?"),
        ["dlg.reboot.text"] = ("Enregistrez votre travail avant de continuer.", "Save your work before continuing."),
        ["dlg.busy.title"] = ("Installation en cours", "Installation in progress"),
        ["dlg.busy.text"] = ("Attendez la fin de l'installation avant de fermer PilotePlus.", "Wait for the installation to finish before closing PilotePlus."),

        ["boost.title"] = ("Boost pour les jeux", "Game boost"),
        ["boost.off"] = ("Libère des ressources pendant que vous jouez. Tout est remis en place quand vous l'arrêtez.", "Frees up resources while you play. Everything is put back when you turn it off."),
        ["boost.on"] = ("Boost actif. Les services en pause seront relancés à l'arrêt.", "Boost is on. Paused services will start again when you turn it off."),
        ["boost.start"] = ("Activer le boost", "Turn on boost"),
        ["boost.stop"] = ("Arrêter le boost", "Turn off boost"),
        ["boost.power"] = ("Mode d'alimentation « Performances élevées »", "“High performance” power plan"),
        ["boost.power.text"] = ("Consomme plus, à éviter sur batterie.", "Uses more power, avoid it on battery."),
        ["boost.services"] = ("Services à mettre en pause", "Services to pause"),
        ["boost.apps"] = ("Applications à fermer", "Apps to close"),
        ["boost.noapps"] = ("Aucune application ouverte.", "No open apps."),
        ["boost.noservices"] = ("Aucun service facultatif en cours.", "No optional services running."),
        ["boost.partial"] = ("Certains éléments n'ont pas pu être modifiés : {0}", "Some items could not be changed: {0}"),
        ["svc.SysMain"] = ("Préchargement des applications en mémoire", "Preloads apps into memory"),
        ["svc.WSearch"] = ("Indexation des fichiers pour la recherche", "Indexes files for search"),
        ["svc.DiagTrack"] = ("Envoi de données de diagnostic à Microsoft", "Sends diagnostic data to Microsoft"),
        ["svc.MapsBroker"] = ("Mise à jour des cartes hors ligne", "Updates offline maps"),
        ["svc.Spooler"] = ("Impression : à garder si vous imprimez", "Printing: keep it if you print"),
        ["svc.Fax"] = ("Envoi et réception de fax", "Sends and receives faxes"),

        ["info.title"] = ("Infos PC", "PC info"),
        ["info.copy"] = ("Copier le rapport", "Copy report"),
        ["info.copied"] = ("Rapport copié", "Report copied"),
        ["info.system"] = ("Système", "System"),
        ["info.os"] = ("Windows", "Windows"),
        ["info.arch"] = ("Architecture", "Architecture"),
        ["info.model"] = ("Modèle", "Model"),
        ["info.pcname"] = ("Nom du PC", "PC name"),
        ["info.cpu"] = ("Processeur", "Processor"),
        ["info.gpu"] = ("Carte graphique", "Graphics card"),
        ["info.memory"] = ("Mémoire", "Memory"),
        ["info.board"] = ("Carte mère", "Motherboard"),
        ["info.storage"] = ("Stockage", "Storage"),
        ["info.name"] = ("Nom", "Name"),
        ["info.cores"] = ("Cœurs / threads", "Cores / threads"),
        ["info.freq"] = ("Fréquence max.", "Max. frequency"),
        ["info.driver"] = ("Pilote", "Driver"),
        ["info.resolution"] = ("Affichage", "Display"),
        ["info.total"] = ("Total", "Total"),
        ["info.module"] = ("Barrette", "Module"),
        ["info.bios"] = ("BIOS", "BIOS"),
        ["info.disk"] = ("Disque", "Disk"),
        ["live.notemp"] = ("Température non disponible", "Temperature unavailable"),
        ["live.used"] = ("{0:0.0} sur {1:0.0} Go utilisés", "{0:0.0} of {1:0.0} GB used"),
        ["unit.gb"] = ("Go", "GB"),
        ["unit.mb"] = ("Mo", "MB"),

        ["bak.title"] = ("Sauvegardes de pilotes", "Driver backups"),
        ["bak.text"] = ("L'ancien pilote est copié ici avant chaque mise à jour.", "The previous driver is copied here before each update."),
        ["bak.empty"] = ("Aucune sauvegarde. La première sera créée à votre prochaine mise à jour de pilote.", "No backups. The first one is created at your next driver update."),
        ["bak.restore"] = ("Restaurer", "Restore"),
        ["bak.delete"] = ("Supprimer la sauvegarde", "Delete backup"),
        ["bak.row"] = ("Version {0}, sauvegardée le {1}", "Version {0}, backed up on {1}"),
        ["bak.confirm.title"] = ("Restaurer ce pilote ?", "Restore this driver?"),
        ["bak.confirm.text"] = ("{0} reviendra à la version {1}. L'écran ou le réseau peut se couper quelques secondes.", "{0} will go back to version {1}. The screen or network may cut out for a few seconds."),
        ["bak.delete.title"] = ("Supprimer cette sauvegarde ?", "Delete this backup?"),
        ["bak.delete.text"] = ("Vous ne pourrez plus revenir à la version {1} de {0}.", "You will no longer be able to go back to version {1} of {0}."),
        ["bak.done"] = ("Pilote restauré", "Driver restored"),
        ["bak.done.text"] = ("{0} utilise de nouveau la version {1}.", "{0} is using version {1} again."),
        ["bak.failed"] = ("La restauration a échoué", "Restore failed"),
        ["btn.delete"] = ("Supprimer", "Delete"),

        ["set.title"] = ("Réglages", "Settings"),
        ["set.appearance"] = ("Apparence", "Appearance"),
        ["set.theme"] = ("Thème", "Theme"),
        ["set.theme.auto"] = ("Comme Windows", "Same as Windows"),
        ["set.theme.light"] = ("Clair", "Light"),
        ["set.theme.dark"] = ("Sombre", "Dark"),
        ["set.language"] = ("Langue", "Language"),
        ["set.language.auto"] = ("Comme Windows", "Same as Windows"),
        ["set.safety"] = ("Sécurité", "Safety"),
        ["set.restorepoint"] = ("Créer un point de restauration Windows avant les mises à jour", "Create a Windows restore point before updating"),
        ["set.backup"] = ("Copier l'ancien pilote avant de le remplacer", "Back up the current driver before replacing it"),
        ["set.ignored"] = ("Pilotes ignorés", "Ignored drivers"),
        ["set.ignored.none"] = ("Aucun pilote ignoré.", "No ignored drivers."),
        ["set.unignore"] = ("Ne plus ignorer", "Stop ignoring"),
        ["set.about"] = ("À propos", "About"),
        ["set.version"] = ("PilotePlus version {0}", "PilotePlus version {0}"),
        ["set.checkupdate"] = ("Rechercher une nouvelle version", "Check for a new version"),
        ["set.uptodate"] = ("Aucune version plus récente trouvée", "No newer version found"),
        ["set.newversion"] = ("La version {0} de PilotePlus est disponible", "PilotePlus version {0} is available"),
        ["set.log"] = ("Ouvrir le journal", "Open log"),
        ["set.credits"] = ("Logiciel gratuit, indépendant de Microsoft et des fabricants cités. Capteurs : LibreHardwareMonitor (MPL 2.0).", "Free software, not affiliated with Microsoft or the manufacturers mentioned. Sensors: LibreHardwareMonitor (MPL 2.0)."),

        ["win.min"] = ("Réduire", "Minimise"),
        ["win.max"] = ("Agrandir", "Maximise"),
        ["win.close"] = ("Fermer", "Close"),
    };
}

/// <summary>Usage en XAML : Text="{s:T nav.drivers}".</summary>
public sealed class TExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider services) =>
        new Binding($"[{key}]") { Source = Loc.Instance, Mode = BindingMode.OneWay }.ProvideValue(services);
}
