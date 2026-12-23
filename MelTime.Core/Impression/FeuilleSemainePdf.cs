using System.Globalization;
using MelTime.Core.Agenda;
using MelTime.Core.Api;

namespace MelTime.Core.Impression;

/// <summary>
/// Feuille de temps d'une semaine, prete a imprimer.
///
/// Une page A4 paysage. Le numero de semaine occupe la place principale : sur
/// une feuille imprimee, c'est ce qu'on cherche en premier. Le tableau porte
/// les sept journees, chaque colonne ayant sa teinte et chaque cellule son
/// cadre ; le bas rassemble les totaux.
///
/// Aucun montant : la feuille sert a attester du temps accompli, pas a servir
/// de bulletin de paie.
/// </summary>
public static class FeuilleSemainePdf
{
    private const double Marge = 40;
    private const double HauteurBandeau = 88;
    private const double HauteurEntete = 26;
    private const double HauteurLigne = 36;

    private static readonly string[] NomsJours =
    {
        "Lundi", "Mardi", "Mercredi", "Jeudi", "Vendredi", "Samedi", "Dimanche"
    };

    /// <summary>Largeur des sept colonnes du tableau, en points.</summary>
    private static readonly double[] Colonnes = { 95, 105, 85, 145, 85, 95, 152 };

    /// <summary>Ardoise du bandeau : bleu tres desature, pour ne pas ecraser la page.</summary>
    private static readonly Couleur Ardoise = new(38, 58, 76);

    /// <summary>Fond de l'en-tete : un gris bleute discret, texte fonce.</summary>
    private static readonly Couleur FondEntete = new(227, 233, 239);

    /// <summary>Fond des lignes paires, a peine teinte.</summary>
    private static readonly Couleur LignePaire = new(247, 248, 250);

    /// <summary>Samedi et dimanche : vert clair, sans masquer les marques.</summary>
    private static readonly Couleur WeekEnd = new(232, 245, 233);

    /// <summary>Arret de travail : rose pale.</summary>
    private static readonly Couleur FondArret = new(253, 235, 235);

    /// <summary>Conge paye : bleu pale.</summary>
    private static readonly Couleur FondConge = new(232, 241, 251);

    /// <summary>Journee de solidarite : ambre pale.</summary>
    private static readonly Couleur FondSolidarite = new(253, 246, 234);

    /// <summary>Jour ferie : violet pale.</summary>
    private static readonly Couleur FondFerie = new(243, 236, 250);

    /// <summary>Filet des cellules : assez soutenu pour rester net a l'impression.</summary>
    private static readonly Couleur FiletCellule = new(169, 183, 196);

    /// <summary>
    /// Compose le document.
    /// </summary>
    public static byte[] Generer(SemaineApi semaine, string nomClient, string? version = null)
    {
        ArgumentNullException.ThrowIfNull(semaine);

        var pdf = new PdfSimple();

        DessinerBandeau(pdf, semaine, nomClient);
        var bas = DessinerTableau(pdf, semaine);
        DessinerTotaux(pdf, semaine, bas);
        DessinerPied(pdf, version);

        return pdf.Rendre();
    }

    private static void DessinerBandeau(PdfSimple pdf, SemaineApi semaine, string nomClient)
    {
        pdf.Rectangle(0, 0, PdfSimple.Largeur, HauteurBandeau, Ardoise);
        pdf.Rectangle(0, HauteurBandeau, PdfSimple.Largeur, 2, Couleur.BleuAccent);

        // Le numero de semaine, en grand : c'est ce qu'on cherche d'abord.
        pdf.Texte(Marge, 22, $"S{semaine.Numero}", 44, gras: true, couleur: Couleur.BleuClair);

        var du = semaine.Jours.FirstOrDefault()?.Date ?? semaine.Lundi;
        var au = semaine.Jours.LastOrDefault()?.Date ?? semaine.Lundi;

        pdf.Texte(Marge + 118, 34, $"du {EnDate(du)}", 14, couleur: Couleur.BleuClair);
        pdf.Texte(Marge + 118, 56, $"au {EnDate(au)}", 14, couleur: Couleur.BleuClair);

        if (!string.IsNullOrWhiteSpace(nomClient))
        {
            pdf.Texte(
                PdfSimple.Largeur - Marge,
                32,
                nomClient,
                14,
                gras: true,
                alignement: 2,
                couleur: Couleur.BleuClair);
        }

        var contrat = TimeSpan.FromMinutes(semaine.ContratHebdomadaireMinutes);

        pdf.Texte(
            PdfSimple.Largeur - Marge,
            56,
            $"Contrat {Durees.Formater(contrat)}",
            11,
            alignement: 2,
            couleur: new Couleur(168, 200, 224));
    }

    /// <summary>Dessine le tableau des jours et retourne son bord inferieur.</summary>
    private static double DessinerTableau(PdfSimple pdf, SemaineApi semaine)
    {
        var haut = 116;
        var largeurTable = PdfSimple.Largeur - 2 * Marge;

        var titres = new[] { "Jour", "Date", "Arrivée", "Pause", "Départ", "Durée", "Observation" };

        // En-tete : fond gris bleute, texte fonce. Le bleu reste aux accents.
        pdf.Rectangle(Marge, haut, largeurTable, HauteurEntete, FondEntete);

        var x = Marge;

        for (var colonne = 0; colonne < Colonnes.Length; colonne++)
        {
            pdf.Texte(
                x + Colonnes[colonne] / 2,
                haut + 9,
                titres[colonne],
                9.5,
                gras: true,
                alignement: 1,
                couleur: Couleur.BleuNuit);

            x += Colonnes[colonne];
        }

        var y = haut + HauteurEntete;

        for (var index = 0; index < 7; index++)
        {
            var jour = semaine.Jours.FirstOrDefault(j => j.Index == index);

            // Le fond suit la nature de la journee : une marque l'emporte sur le
            // week-end, qui l'emporte sur l'alternance des lignes.
            var fond = FondDeLigne(index, jour);

            if (fond is not null)
            {
                pdf.Rectangle(Marge, y, largeurTable, HauteurLigne, fond.Value);
            }

            x = Marge;

            var valeurs = new[]
            {
                NomsJours[index],
                jour is null ? "—" : Court(jour.Date),
                jour?.Arrivee ?? "—",
                EnPause(jour),
                jour?.Depart ?? "—",
                jour?.Travaille ?? "—",
                Observation(jour)
            };

            for (var colonne = 0; colonne < Colonnes.Length; colonne++)
            {
                var alignement = colonne is 0 or 6 ? 0 : 1;
                var position = alignement == 0 ? x + 8 : x + Colonnes[colonne] / 2;

                pdf.Texte(
                    position,
                    y + 12,
                    valeurs[colonne],
                    10.5,
                    gras: colonne == 5,
                    alignement: alignement,
                    couleur: CouleurDe(colonne, jour));

                x += Colonnes[colonne];
            }

            y += HauteurLigne;
        }

        // Cadre des cellules : traits francs, 0,9 pt, pour rester nets a
        // l'impression comme a l'ecran. Le pourtour est plus epais.
        for (var ligne = 0; ligne <= 7; ligne++)
        {
            pdf.Trait(Marge, haut + HauteurEntete + ligne * HauteurLigne, largeurTable, 0.9, FiletCellule);
        }

        x = Marge;

        for (var colonne = 0; colonne <= Colonnes.Length; colonne++)
        {
            pdf.TraitVertical(x, haut, y - haut, 0.9, FiletCellule);

            if (colonne < Colonnes.Length)
            {
                x += Colonnes[colonne];
            }
        }

        // Pourtour : un filet plus marque ferme le tableau.
        pdf.Cadre(Marge, haut, largeurTable, y - haut, 1.4, FiletCellule);

        return y;
    }

    private static void DessinerTotaux(PdfSimple pdf, SemaineApi semaine, double haut)
    {
        var y = haut + 28;
        var largeur = PdfSimple.Largeur - 2 * Marge;

        pdf.Rectangle(Marge, y, largeur, 84, Couleur.FondTotaux);
        // Contour franc : l'encadre des totaux ferme la page, il doit se voir.
        pdf.Cadre(Marge, y, largeur, 84, 1.6, FiletCellule);

        var travaille = EnDuree(semaine.TotalTravaille);
        var solidarite = EnDuree(semaine.Solidarite);
        var ferie = EnDuree(semaine.Ferie);
        var conge = EnDuree(semaine.CongePaye);
        var maladie = EnDuree(semaine.MaladiePayee);

        // Bloc 1 : le travail effectif, suivi des corrections signees.
        // La meme presentation que dans les clients, pour qu'une feuille
        // imprimee et un ecran ne racontent pas deux choses differentes.
        pdf.Texte(Marge + 14, y + 12, "Travaillé", 10, couleur: Couleur.TexteSecondaire);
        pdf.Texte(Marge + 14, y + 28, Durees.Formater(travaille), 20, gras: true, couleur: Couleur.BleuAccent);

        var note = Marge + 110;

        if (ferie > TimeSpan.Zero)
        {
            pdf.Texte(
                note,
                y + 34,
                $"+ ({Durees.Formater(ferie)}) férié",
                9,
                couleur: Couleur.Violet);

            note += 92;
        }

        if (conge > TimeSpan.Zero)
        {
            pdf.Texte(
                note,
                y + 34,
                $"+ ({Durees.Formater(conge)}) congé",
                9,
                couleur: Couleur.BleuAccent);

            note += 92;
        }

        if (maladie > TimeSpan.Zero)
        {
            pdf.Texte(
                note,
                y + 34,
                $"+ ({Durees.Formater(maladie)}) maladie",
                9,
                couleur: Couleur.Rouge);

            note += 92;
        }

        if (solidarite > TimeSpan.Zero)
        {
            pdf.Texte(
                note,
                y + 34,
                $"− ({Durees.Formater(solidarite)}) solidarité",
                9,
                couleur: Couleur.Ambre);
        }

        // Bloc 2 : les majorations, en une ligne.
        pdf.Texte(Marge + 262, y + 12, "Majorations", 10, couleur: Couleur.TexteSecondaire);

        pdf.Texte(Marge + 262, y + 28, semaine.SupDix, 13, gras: true, couleur: Couleur.BleuAccent);
        pdf.Texte(Marge + 306, y + 31, "à 10 %", 9, couleur: Couleur.TexteSecondaire);

        pdf.Texte(Marge + 360, y + 28, semaine.SupVingtCinq, 13, gras: true, couleur: Couleur.BleuNuit);
        pdf.Texte(Marge + 404, y + 31, "à 25 %", 9, couleur: Couleur.TexteSecondaire);

        pdf.Texte(Marge + 458, y + 28, semaine.Dimanche, 13, gras: true, couleur: Couleur.Violet);
        pdf.Texte(Marge + 502, y + 31, "dimanche", 9, couleur: Couleur.TexteSecondaire);

        // Bloc 3 : le manque au contrat. Le ferie chome couvre le contrat,
        // meme s'il n'est pas du travail effectif.
        var contrat = TimeSpan.FromMinutes(semaine.ContratHebdomadaireMinutes);
        var couvert = travaille + ferie + conge + maladie;
        var manque = couvert < contrat ? contrat - couvert : TimeSpan.Zero;

        pdf.Texte(Marge + 620, y + 12, "Manque", 10, couleur: Couleur.TexteSecondaire);
        pdf.Texte(
            Marge + 620,
            y + 28,
            manque > TimeSpan.Zero ? Durees.Formater(manque) : "aucun",
            manque > TimeSpan.Zero ? 20 : 13,
            gras: manque > TimeSpan.Zero,
            couleur: manque > TimeSpan.Zero ? Couleur.Rouge : Couleur.TexteSecondaire);
    }

    private static void DessinerPied(PdfSimple pdf, string? version)
    {
        var mention = $"Édité le {DateTime.Now.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}";

        if (!string.IsNullOrWhiteSpace(version))
        {
            mention += $"  ·  MelTime {version}";
        }

        pdf.Trait(Marge, PdfSimple.Hauteur - 40, PdfSimple.Largeur - 2 * Marge, 0.4, Couleur.Filet);
        pdf.Texte(Marge, PdfSimple.Hauteur - 32, mention, 8, couleur: Couleur.TexteSecondaire);
    }

    /// <summary>
    /// Fond d'une ligne du tableau.
    ///
    /// Les marques passent avant le week-end : un samedi en conge reste bleu,
    /// un dimanche ferie reste violet. Null laisse la ligne blanche.
    /// </summary>
    private static Couleur? FondDeLigne(int index, JourApi? jour)
    {
        var observation = Observation(jour);

        if (observation.Length > 0)
        {
            return observation switch
            {
                "Arrêt non payé" or "Arrêt maladie" => FondArret,
                "Congé payé" => FondConge,
                "Solidarité" => FondSolidarite,
                "Férié" => FondFerie,
                _ => null
            };
        }

        // Samedi et dimanche : vert clair.
        if (index is 5 or 6)
        {
            return WeekEnd;
        }

        return index % 2 == 1 ? LignePaire : null;
    }

    /// <summary>Couleur d'une cellule, selon la colonne et l'etat de la journee.</summary>
    private static Couleur CouleurDe(int colonne, JourApi? jour)
    {
        var observation = Observation(jour);

        return colonne switch
        {
            // La duree porte la couleur de l'observation, comme dans le client.
            5 => observation switch
            {
                "Arrêt non payé" or "Arrêt maladie" => Couleur.Rouge,
                "Congé payé" => Couleur.BleuAccent,
                "Solidarité" => Couleur.Ambre,
                "Férié" => Couleur.Violet,
                _ => Couleur.BleuAccent
            },

            6 => observation switch
            {
                "Arrêt non payé" or "Arrêt maladie" => Couleur.Rouge,
                "Congé payé" => Couleur.BleuAccent,
                "Solidarité" => Couleur.Ambre,
                "Férié" => Couleur.Violet,
                _ => Couleur.TexteSecondaire
            },

            // Les horaires absents restent discrets.
            >= 2 and <= 4 => jour?.Arrivee is null ? Couleur.Gris : Couleur.Texte,

            _ => Couleur.Texte
        };
    }

    /// <summary>Pause sous la forme « 12:00 - 13:00 », ou un tiret si absente.</summary>
    private static string EnPause(JourApi? jour)
    {
        if (jour is null || jour.PauseDebut is null || jour.PauseFin is null)
        {
            return "—";
        }

        return $"{jour.PauseDebut} - {jour.PauseFin}";
    }

    /// <summary>Motif de la journee, tel qu'il doit apparaitre sur le papier.</summary>
    private static string Observation(JourApi? jour)
    {
        if (jour is null)
        {
            return string.Empty;
        }

        if (jour.MaladieNonPayee)
        {
            return "Arrêt non payé";
        }

        if (jour.Maladie)
        {
            return "Arrêt maladie";
        }

        if (jour.Conge)
        {
            return "Congé payé";
        }

        if (jour.Solidarite)
        {
            return "Solidarité";
        }

        if (jour.Ferie)
        {
            return "Férié";
        }

        return string.Empty;
    }

    private static string EnDate(string date) =>
        DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var valeur)
            ? valeur.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
            : date;

    private static string Court(string date) =>
        DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var valeur)
            ? valeur.ToString("ddd dd/MM", CultureInfo.GetCultureInfo("fr-FR"))
            : date;

    /// <summary>Relit une duree transmise par l'API, au format « hh:mm ».</summary>
    private static TimeSpan EnDuree(string? texte)
    {
        if (string.IsNullOrWhiteSpace(texte))
        {
            return TimeSpan.Zero;
        }

        var negatif = texte.StartsWith("-", StringComparison.Ordinal);

        if (negatif)
        {
            texte = texte[1..];
        }

        var morceaux = texte.Split(':');

        if (morceaux.Length != 2
            || !int.TryParse(morceaux[0], NumberStyles.None, CultureInfo.InvariantCulture, out var heures)
            || !int.TryParse(morceaux[1], NumberStyles.None, CultureInfo.InvariantCulture, out var minutes))
        {
            return TimeSpan.Zero;
        }

        var duree = TimeSpan.FromMinutes(heures * 60 + minutes);
        return negatif ? duree.Negate() : duree;
    }
}
