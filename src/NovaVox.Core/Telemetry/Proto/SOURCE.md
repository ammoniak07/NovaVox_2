# Provenance des fichiers .proto

`sc/game/telemetry/v1/api.proto` et `sc/game/telemetry/v1/types.proto`
sont des copies telles quelles des schémas publiés par Cloud Imperium
Games dans leur SDK officiel :

https://github.com/cig-oss/starcitizen-sdk

| Élément | Valeur |
|---|---|
| Version du jeu à la récupération | Star Citizen Alpha 5.0.0 (PTU) |
| Version du SDK (tag) | sc-5.0.4 |
| Schéma de télémétrie | `sc.game.telemetry.v1` |

Le schéma peut changer **sans préavis** à chaque patch du jeu (voir
SCHEMAS.md du dépôt SDK) : avant de passer ces fichiers à jour, comparer
avec la nouvelle version publiée plutôt que de supposer une
compatibilité ascendante.

Licence des fichiers .proto eux-mêmes : Star Citizen Developer Terms and
Licence (voir le dépôt SDK ci-dessus) — usage non commercial uniquement,
compatible avec la licence PolyForm Noncommercial de NovaVox.
