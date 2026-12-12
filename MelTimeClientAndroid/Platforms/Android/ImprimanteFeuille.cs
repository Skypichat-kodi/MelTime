using Android.Content;
using Android.OS;
using Android.Print;
using Android.Runtime;

namespace MelTimeClientAndroid;

/// <summary>
/// Impression d'un PDF par la boite de dialogue d'Android.
///
/// Passer par le partage laissait le service d'impression choisir son papier :
/// il prenait du portrait et reduisait la feuille. Ici le papier est fixe une
/// fois pour toutes (A4 paysage, sans marge). L'option « Enregistrer en PDF »
/// du systeme reste disponible : elle utilise alors le meme format.
/// </summary>
public static class ImprimanteFeuille
{
    /// <summary>Valeur de ORIENTATION_LANDSCAPE dans l'API Android.</summary>
    private const int OrientationPaysage = 2;

    /// <summary>
    /// Ouvre la boite d'impression. Retourne faux si le service n'est pas
    /// disponible, ce qui laisse a l'appelant la possibilite de partager
    /// le fichier autrement.
    /// </summary>
    public static bool Imprimer(byte[] octets, string titre)
    {
        if (Platform.CurrentActivity is not Android.App.Activity activite)
        {
            return false;
        }

        if (activite.GetSystemService(Context.PrintService) is not PrintManager gestionnaire)
        {
            return false;
        }

        var constructeur = new PrintAttributes.Builder()
            .SetMediaSize(PrintAttributes.MediaSize.IsoA4)
            .SetMinMargins(PrintAttributes.Margins.NoMargins);

        ImposerPaysage(constructeur);

        gestionnaire.Print(titre, new Adaptateur(octets, titre), constructeur.Build());
        return true;
    }

    /// <summary>
    /// Impose l'orientation paysage.
    ///
    /// La liaison .NET de l'API 36 n'expose pas setOrientation : la methode
    /// Java est appelee directement. En cas d'echec, l'impression reste
    /// possible, avec l'orientation choisie par le systeme.
    /// </summary>
    private static void ImposerPaysage(PrintAttributes.Builder constructeur)
    {
        try
        {
            var classe = JNIEnv.FindClass("android/print/PrintAttributes$Builder");

            if (classe == IntPtr.Zero)
            {
                return;
            }

            var methode = JNIEnv.GetMethodID(
                classe,
                "setOrientation",
                "(I)Landroid/print/PrintAttributes$Builder;");

            if (methode == IntPtr.Zero)
            {
                return;
            }

            var resultat = JNIEnv.CallObjectMethod(constructeur.Handle, methode, new JValue(OrientationPaysage));

            if (resultat != IntPtr.Zero)
            {
                JNIEnv.DeleteLocalRef(resultat);
            }
        }
        catch (Exception)
        {
            // Sans orientation imposee, la feuille reste correcte : seule la
            // presentation du dialogue change.
        }
    }

    /// <summary>
    /// Fournit le PDF au systeme. Le document ne contient qu'une page, deja
    /// mise en page : il suffit de la recopier dans le flux demande.
    /// </summary>
    private sealed class Adaptateur : PrintDocumentAdapter
    {
        private readonly byte[] _octets;
        private readonly string _titre;

        public Adaptateur(byte[] octets, string titre)
        {
            _octets = octets;
            _titre = titre;
        }

        public override void OnLayout(
            PrintAttributes? oldAttributes,
            PrintAttributes? newAttributes,
            CancellationSignal? cancellationSignal,
            LayoutResultCallback? callback,
            Bundle? extras)
        {
            if (callback is null)
            {
                return;
            }

            if (cancellationSignal?.IsCanceled == true)
            {
                callback.OnLayoutCancelled();
                return;
            }

            var information = new PrintDocumentInfo.Builder(_titre + ".pdf")
                .SetContentType(PrintContentType.Document)
                .SetPageCount(1)
                .Build();

            callback.OnLayoutFinished(information, true);
        }

        public override void OnWrite(
            PageRange[]? pages,
            ParcelFileDescriptor? destination,
            CancellationSignal? cancellationSignal,
            WriteResultCallback? callback)
        {
            if (destination is null || callback is null)
            {
                return;
            }

            try
            {
                using var flux = new Java.IO.FileOutputStream(destination.FileDescriptor);
                flux.Write(_octets);
                flux.Flush();

                callback.OnWriteFinished(new[] { PageRange.AllPages });
            }
            catch (Java.IO.IOException ex)
            {
                callback.OnWriteFailed(ex.Message);
            }
        }
    }
}
