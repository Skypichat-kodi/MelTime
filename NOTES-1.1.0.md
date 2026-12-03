## MelTime 1.1.0

Première version publiée depuis la 1.0.0. Elle remet les calculs de paie
d'aplomb et ajoute trois notions métier.

### Calculs

- **Heures supplémentaires** fondées sur le seuil légal de **35 h** : 10 %
  jusqu'à 39 h, puis 25 %. Le contrat hebdomadaire n'entre plus dans ce calcul,
  il ne sert qu'à mesurer le manque.
- **Majoration du dimanche** de 50 %, sans cumul avec celle des heures
  supplémentaires : une heure ne reçoit qu'une majoration.
- **Taux horaire** calculé sur **151,67 h** (35 × 52 / 12), et non sur la
  mensualisation du contrat.
- **Manque mensuel** par mensualisation sur 151,67 h.
- **Heures supplémentaires du mois** : somme exacte des trois tranches, sans
  compter les journées d'un autre mois.

### Nouvelles fonctions

- **Journée de solidarité** : travaillée mais non payée. Une pastille dédiée
  dans la colonne DIF du client Windows, une case sur Android. Ses heures
  restent dans le total, mais sont retirées des salaires.
- **Jour férié chômé** : payé au volume prévu par le calendrier. Ses heures
  s'affichent en rouge, pour marquer qu'elles ne sont pas accomplies.
- **Statistiques à neuf colonnes** : PÉRIODE, SUP. 10 %, SUP. 25 %, DIM. 50 %,
  MANQ., DIFF., TRAVAILLÉ, BRUT, NET. Chiffres seuls, jamais de libellé.

### Interfaces

- Client Windows : message « Service injoignable » avec bouton **Réessayer**
  quand le service ne répond pas au démarrage, au lieu d'une fermeture muette.
- Android : statistiques resserrées et colonne TRAVAILLÉ élargie, onglet
  Contrat compacté sur trois lignes, part de solidarité colorée.

### Contenu de la release

| Fichier | Destination |
|---|---|
| `MelTimeServeur-1.1.0.exe` | serveur Windows (service, tray, interface d'administration) |
| `MelTimeClient-1.1.0.exe` | client Windows |
| `MelTimeClientAndroid.apk` | client Android (.NET 10) |

**Installer le serveur en premier** : il crée les colonnes nouvelles
(`solidarite`) par migration automatique. Les bases existantes sont conservées.
