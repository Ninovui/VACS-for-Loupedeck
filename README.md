# VACS for Loupedeck

🇫🇷 [Français](#français) · 🇬🇧 [English](#english)

![Boutons / Buttons](docs/preview.png)

---

## Français

Commande [vacs](https://github.com/vacs-project/vacs) depuis un Loupedeck : statut, appels, appels directs
et SAY AGAIN. Utilise son [API Remote Control](https://docs.vacs.network/advanced/remote-api), qui peut
changer d'une version à l'autre. Liste des stations françaises et fréquences :
[vacs-data](https://github.com/vacs-project/vacs-data) (MIT). Projet communautaire, sans lien avec vacs,
VATSIM ni Logitech.

### Prérequis

- Windows et Logi Plugin Service 6.4 ou plus récent
- vacs, avec Remote Control activé (voir ci-dessous)

### Installation

1. Télécharge le fichier `.lplug4` dans les [Releases](../../releases).
2. Double-clique dessus.
3. Dans vacs : **Settings > Advanced > Remote Control**, avec l'adresse `127.0.0.1:9600`.
4. Dans Loupedeck, affiche le plugin **vacs** et glisse ses actions sur tes touches. Rien à régler.

### Les boutons du téléphone

| Action | Affichage | Appui |
| --- | --- | --- |
| **vacs status** | Vert : connecté, avec ta position. Jaune : au téléphone. Rouge OFF : vacs fermé. Rouge DISC : déconnecté | - |
| **Décrocher / Raccrocher** | Gris : rien. Jaune clignotant : appel. Rouge et jaune : appel prioritaire. Avec l'appelant, et +1 s'il y en a d'autres. Rouge : en appel, avec le correspondant. Coupé en deux : en appel (en bas), et un autre appelle (en haut, clignote) | Court : raccroche (ou annule ton appel), et décroche si tu n'es pas en appel. Long : raccroche et prend l'appel suivant |
| **SAY AGAIN** (un seul bouton) | Bleu : prêt. Jaune : réécoute. Rouge RIEN : rien d'enregistré. Rouge ERREUR : refusé par vacs | Rejoue la dernière transmission radio ; un autre appui arrête |

SAY AGAIN demande que la radio et l'enregistrement (Playback) soient activés dans vacs.

### Les appels directs

| Couleur | Signification |
| --- | --- |
| Bleu | En ligne : un appui l'appelle |
| Sombre | Hors ligne, ou c'est toi |
| Jaune | En appel, ou elle t'appelle : un appui décroche ou raccroche |
| Rouge | Appel refusé ou impossible, pendant 3 secondes |

**Appui long : appel prioritaire.** Il sonne en rouge et jaune. Il est refusé si les appels prioritaires sont
désactivés dans vacs.

Trois façons de choisir la station, dans le dossier **Direct call** :

1. **Par FIR, plateforme et position** : par exemple LFMM - Marseille, LFML - Marseille Provence,
   Tour - 133.105. Les noms et les fréquences sont ceux de vacs.
2. **Appris depuis vacs** (16 boutons) : fais un appui long sur un bouton vide, puis appelle la station dans
   vacs dans les 30 secondes. Elle sonne vraiment. Chaque position a sa propre mémoire. Pour en changer :
   appuie sur **Changer un bouton appris**, puis sur le bouton dans les 10 secondes.
3. **Automatique** (16 boutons) : la première station en ligne, la deuxième, etc., dans l'ordre de ta page
   vacs.

Pendant un appel, un appel direct vers une autre station ne fait rien, pour ne pas créer de conférence par
erreur.

### En cas de problème

- **OFF alors que vacs est ouvert** : vérifie Remote Control et son adresse.
- **SAY AGAIN affiche RIEN** : vacs n'a encore enregistré aucune transmission.

---

## English

Controls [vacs](https://github.com/vacs-project/vacs) from a Loupedeck: status, calls, direct calls and SAY
AGAIN. Uses its [Remote Control API](https://docs.vacs.network/advanced/remote-api), which may change from
one version to the next. List of French stations and frequencies:
[vacs-data](https://github.com/vacs-project/vacs-data) (MIT). Community project, not affiliated with vacs,
VATSIM or Logitech.

### Requirements

- Windows and Logi Plugin Service 6.4 or later
- vacs, with Remote Control on (see below)

### Installation

1. Download the `.lplug4` file from the [Releases](../../releases).
2. Double-click it.
3. In vacs: **Settings > Advanced > Remote Control**, with the address `127.0.0.1:9600`.
4. In Loupedeck, show the **vacs** plugin and drag its actions onto your keys. Nothing to set.

### Phone buttons

The actions have French names in Loupedeck.

| Action | Shows | Press |
| --- | --- | --- |
| **vacs status** | Green: connected, with your position. Yellow: on the phone. Red OFF: vacs is closed. Red DISC: disconnected | - |
| **Décrocher / Raccrocher** (answer / hang up) | Gray: nothing. Blinking yellow: call. Red and yellow: priority call. With the caller, and +1 if there are others. Red: in a call, with the other party. Cut in two: in a call (below), and someone else is calling (above, blinking) | Short: hangs up (or cancels your call), and answers if you aren't in a call. Long: hangs up and takes the next call |
| **SAY AGAIN** (a single button) | Blue: ready. Yellow: replaying. Red RIEN: nothing recorded. Red ERREUR: refused by vacs | Replays the last radio transmission; another press stops it |

SAY AGAIN needs the radio and the recording (Playback) to be on in vacs.

### Direct calls

| Color | Meaning |
| --- | --- |
| Blue | Online: a press calls it |
| Dark | Offline, or it is you |
| Yellow | In a call, or it is calling you: a press answers or hangs up |
| Red | Call refused or impossible, for 3 seconds |

**Long press: priority call.** It rings in red and yellow. It is refused if the priority calls are off in
vacs.

Three ways to choose the station, in the **Direct call** folder:

1. **By FIR, platform and position**: for instance LFMM - Marseille, LFML - Marseille Provence,
   Tour - 133.105 (tower). The names and the frequencies are the ones of vacs. French stations only.
2. **Appris depuis vacs** (learned from vacs, 16 buttons): long press an empty button, then call the
   station in vacs within 30 seconds. It really rings. Each position has its own memory. Works for any station.
   To change it: press **Changer un bouton appris**, then the button within 10 seconds.
3. **Automatique** (automatic, 16 buttons): the first station online, the second one, and so on, in the
   order of your vacs page.

During a call, a direct call to another station does nothing, so as not to create a conference by mistake.

### Troubleshooting

- **OFF while vacs is open**: check Remote Control and its address.
- **SAY AGAIN shows RIEN**: vacs hasn't recorded any transmission yet.
