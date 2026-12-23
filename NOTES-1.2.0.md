## MelTime 1.2.0

Version publiée le 23 décembre 2026. Nouveautés principales : l'export PDF de la
semaine, une organisation du client Windows alignée sur Android, et des congés
calculés sur la période légale du 1ᵉʳ juin au 31 mai.

### Export PDF

- Bouton **imprimante** dans les deux clients : la semaine affichée est produite
  en **A4 paysage**, avec en-tête (semaine en grand, dates, nom, contrat), les
  sept jours, les totaux (travaillé, majorations, manque) et les absences.
- Windows : le PDF s'ouvre directement dans le lecteur par défaut ; on l'enregistre
  ensuite depuis le navigateur ou le lecteur.
- Android : ouverture directe de la boîte d'impression, papier A4 paysage imposé ;
  l'option système « Enregistrer en PDF » reste disponible.
- Mise en page : en-tête neutre, cellules délimitées, week-ends en vert clair,
  couleurs de marque (férié violet, congé bleu, maladie rouge, solidarité ambre).

### Client Windows

- **Barre de boutons comme sur Android** : Mon contrat, Cal/défaut, Mon salaire,
  Statistiques, imprimante, Recharger, Enregistrer.
- Trois **fenêtres dédiées** : Contrat (durée, début, carence), Salaire (brut, net,
  prix de l'heure), Statistiques (semaine, mois, 52 semaines).
- La fenêtre principale ne garde que la navigation, la grille des jours et le total ;
  elle est plus compacte.
- Le sélecteur de date est passé en trois listes (jour, mois, année) au thème sombre.

### Congés payés

- Acquisition sur la **période du 1ᵉʳ juin au 31 mai** : 2,5 jours par mois entier,
  plafond 25 jours.
- Les jours pris sont comptés depuis le 1ᵉʳ juin.

### Fériés, congés et arrêts

- Un **jour férié chômé**, un **congé payé** ou un **arrêt maladie** sont payés et
  couvrent le contrat, mais ne comptent plus comme temps de travail effectif et
  **ne produisent plus de majoration**.
- Leurs champs d'horaires restent vides ; leur durée vient du calendrier et
  s'affiche dans sa couleur.
- La journée de **solidarité** reste travaillée mais non payée.
- Colonne TRAVAILLÉ : travail effectif suivi des corrections signées
  (`32:00 + (07:00) férié + (08:00) congé − (04:45) solidarité`).

### Android

- Statistiques : **défilement horizontal** du tableau, colonne TRAVAILLÉ élargie
  (360 dp) et alignée à gauche.
- **Icône de notification** MelTime (calendrier monochrome et logo), au lieu de
  l'icône par défaut du système.
- Impression : papier A4 paysage imposé.

### Outillage

- `build-android.bat` vérifie le SDK .NET 10 et signale clairement son absence.
- Les scripts détectent les codes de retour négatifs de `dotnet` (un échec ne passe
  plus pour un succès).

### Contenu de la release

| Fichier | Destination |
|---|---|
| `MelTimeServeur-1.2.0.exe` | serveur Windows (service, tray, interface d'administration) |
| `MelTimeClient-1.2.0.exe` | client Windows |
| `MelTimeClientAndroid.apk` | client Android (.NET 10) |

**Installer le serveur en premier** : il porte les calculs (congés, fériés, arrêts).
Les bases existantes sont conservées.
