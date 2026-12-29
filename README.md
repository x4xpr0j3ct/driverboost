# PilotePlus

Logiciel gratuit pour Windows 10 et 11 (64 bits) qui trouve les pilotes obsolètes et les met à jour.

![Page Pilotes, données de démonstration](docs/pilotes.png)

## Fonctions

- **Pilotes** : analyse les périphériques, cherche les pilotes sur Windows Update et dans le [catalogue](catalog/README.md), puis les installe un par un ou tous ensemble.
- **Composants de jeu** : installe les Visual C++, DirectX 9 et XNA manquants depuis les serveurs de Microsoft.
- **Sauvegardes** : crée un point de restauration et copie l'ancien pilote avant chaque mise à jour. Un bouton permet de revenir en arrière.
- **Boost** : pendant le jeu, met en pause des services facultatifs, ferme les applications choisies et passe en « Performances élevées ». Tout est remis en place à l'arrêt, sauf les applications fermées.
- **Infos PC** : matériel, charge et températures. Certaines températures ne sont pas accessibles sur tous les PC.
- Français et anglais, thèmes clair et sombre.

## Installation

Télécharger `PilotePlus-x.y.z-Setup.exe` depuis la page [Releases](https://github.com/x4xpr0j3ct/driverboost/releases), ou l'archive `portable.zip` à décompresser.

Le programme n'est pas signé par un certificat payant : Windows SmartScreen peut afficher un avertissement au premier lancement.

## Sécurité

- Un installateur n'est lancé que s'il vient d'un site de fabricant connu et porte une signature numérique valide de l'éditeur attendu. Ces deux listes sont dans le programme ([DownloadPolicy.cs](src/PilotePlus.Core/DownloadPolicy.cs)), pas dans le catalogue en ligne.
- Si l'ancien pilote ne peut pas être copié, le nouveau n'est pas installé.
- Le programme n'envoie aucune donnée à PilotePlus. Il contacte Windows Update, les sites des fabricants et GitHub (catalogue, nouvelle version).

Les données sont dans `C:\ProgramData\PilotePlus` (sauvegardes, journal). La désinstallation les conserve.

## Développement

```
dotnet test tests/PilotePlus.Tests   # tests, sous Windows ou Linux
./build.sh                           # installateur et archive dans dist/ (Linux ou WSL : .NET 10, nsis, zip)
```

| Option de PilotePlus.exe | Effet |
|---|---|
| `--demo` | Interface avec des données fictives, ne modifie rien |
| `--diagnostic rapport.txt` | Analyse sans interface, n'installe rien |
| `--screenshots dossier` | Enregistre une image de chaque page en mode démo |

Le numéro de version se change à un seul endroit : `Directory.Build.props`. Pour publier, créer un tag identique, par exemple `v1.0.0` : GitHub Actions construit, teste sur Windows et crée la Release.

PilotePlus n'est lié ni à Microsoft, ni à IObit, ni aux fabricants cités. Composants utilisés : [NOTICES.txt](NOTICES.txt).
