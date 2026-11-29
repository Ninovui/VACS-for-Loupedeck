# vacs pour Loupedeck

Plugin communautaire (C#, Logi Actions SDK), sans lien avec le projet
[vacs](https://github.com/vacs-project/vacs). Utilise son
[API Remote Control](https://docs.vacs.network/advanced/remote-api), qui peut changer d'une version
à l'autre. Liste des stations françaises : [vacs-data](https://github.com/vacs-project/vacs-data) (MIT).

## À activer dans vacs

Settings > Advanced > Remote Control, avec l'adresse `127.0.0.1:9600` (et non `0.0.0.0:9600`, qui
ouvrirait vacs, sans mot de passe, à tout le réseau).

## Actions

Toutes se glissent telles quelles : ni nom, ni formulaire.

| Action | Affichage | Appui |
| --- | --- | --- |
| vacs status | Vert : connecté. Jaune : au téléphone. Rouge : déconnecté. Avec ta position | - |
| Answer call | Gris : rien. Jaune clignotant : appel. Rouge et jaune : appel prioritaire. Avec l'appelant | Décroche |
| Hang up | Rouge pendant un appel | Raccroche, ou annule l'appel en cours d'émission |
| Direct call | Bleu : en ligne. Sombre : hors ligne. Jaune : en appel ou qui appelle. Rouge : refusé | Appelle, décroche ou raccroche cette station |

## Choisir la station d'un Direct call

Dans le dossier Direct call :

1. **FIR, plateforme, position** : par exemple LFMM - Marseille, LFML - Marseille Provence, Tour,
   avec la fréquence. Les noms et les fréquences sont ceux de vacs.
2. **Appris depuis vacs** (16 boutons) : appui long, puis appelle la station dans vacs dans les
   30 secondes (elle sonne vraiment). La mémoire est propre à chaque position.
3. **Automatique** (16 boutons) : la n-ième station en ligne, dans l'ordre de ta page vacs.

Pendant un appel, un Direct call vers une autre station ne fait rien, pour ne pas créer de
conférence par erreur.

## Compiler et vérifier

    powershell -ExecutionPolicy Bypass -File build.ps1
    cd tests
    dotnet run
