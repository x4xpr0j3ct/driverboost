# Catalogue PilotePlus

`catalog.json` est téléchargé par le programme à chaque analyse, depuis la branche `main`. Une copie est intégrée au programme pour le cas où GitHub est inaccessible.

- `vendors` : page officielle d'un fabricant, proposée dans le menu « … » d'un périphérique.
- `components` : composants de jeu. La présence est détectée par le nom dans les programmes installés (`detectName`, expression régulière) ou par un fichier de `System32` (`detectFile`). Un composant s'installe depuis `url`, ou avec winget si `wingetId` est rempli.
- `brands` : logiciel officiel d'une marque, installé avec winget (`wingetId`) et proposé quand un identifiant matériel contient `match`.
- `makers` : page d'assistance du fabricant du PC ou de la carte mère.
- `drivers` : pilotes publiés par un fabricant sous forme d'installateur. La liste est vide pour l'instant.

## Ajouter un pilote

```json
{
  "id": "exemple-net",
  "name": "Pilote réseau d'exemple",
  "className": "Net",
  "provider": "Intel",
  "version": "1.2.3.4",
  "date": "2026-01-31",
  "hardwareIds": ["PCI\\VEN_8086&DEV_15BB"],
  "url": "https://downloadmirror.intel.com/…/pilote.exe",
  "publisher": "Intel Corporation",
  "sha256": "64 caractères hexadécimaux",
  "silentArgs": "/quiet /norestart"
}
```

- `hardwareIds` : identifiants exacts, copiés avec « … » puis « Copier l'identifiant matériel ». La forme courte `VEN_…&DEV_…` couvre toutes les variantes de la puce.
- `url` : lien direct en HTTPS vers le site du fabricant.
- `publisher` : nom exact du signataire (propriétés du fichier, onglet « Signatures numériques »).
- Le site et l'éditeur doivent figurer dans `src/PilotePlus.Core/DownloadPolicy.cs`, sinon l'entrée est ignorée.

`dotnet test tests/PilotePlus.Tests` échoue si une entrée du catalogue est refusée.
