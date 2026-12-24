using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using ArcGIS.Desktop.Core;
using ArcGIS.Desktop.Framework;
using ArcGIS.Desktop.Framework.Threading.Tasks;
using ArcGIS.Desktop.Layouts;
using Button = ArcGIS.Desktop.Framework.Contracts.Button;
using CheckBox = ArcGIS.Desktop.Framework.Contracts.CheckBox;
using MessageBox = ArcGIS.Desktop.Framework.Dialogs.MessageBox;

namespace StackAlignAddIn
{
  /// <summary>
  /// "Meduspremnik" za poziciju i velicinu jednog elementa.
  /// Sve se cuva u MILIMETRIMA, pa lijepljenje radi i izmedu layouta
  /// s razlicitim page units (mm / inch / point).
  /// Pozicija = gornji lijevi kut nerotiranih bounds-a.
  /// </summary>
  internal static class PositionClipboard
  {
    /// <summary>Pro "state" koji pali gumbe za lijepljenje (vidi Config.daml).</summary>
    public const string StateId = "stackalign_hasCopiedPosition";

    public static bool HasValue { get; private set; }
    public static double LeftMm { get; private set; }
    public static double TopMm { get; private set; }
    public static double WidthMm { get; private set; }
    public static double HeightMm { get; private set; }
    public static string SourceName { get; private set; }

    public static void Set(double leftMm, double topMm, double widthMm, double heightMm, string name)
    {
      LeftMm = leftMm; TopMm = topMm; WidthMm = widthMm; HeightMm = heightMm;
      SourceName = name;
      HasValue = true;
    }
  }

  /// <summary>Kopiraj poziciju i velicinu tocno jednog odabranog elementa.</summary>
  internal class CopyPositionButton : Button
  {
    protected override async void OnClick()
    {
      try
      {
        var layoutView = LayoutView.Active;
        if (layoutView == null) { MessageBox.Show(LayoutHelpers.MsgNoLayout, LayoutHelpers.DialogTitle); return; }

        string message = await QueuedTask.Run(() =>
        {
          var layout = layoutView.Layout;
          var sel = layout.GetSelectedElements();
          if (sel == null || sel.Count != 1)
            return "Za kopiranje odaberi tocno 1 element.";

          var page = layout.GetPage();
          var b = sel[0].GetBounds(false);
          PositionClipboard.Set(
            LayoutHelpers.PageUnitsToMm(b.XMin,   page),
            LayoutHelpers.PageUnitsToMm(b.YMax,   page),
            LayoutHelpers.PageUnitsToMm(b.Width,  page),
            LayoutHelpers.PageUnitsToMm(b.Height, page),
            sel[0].Name);
          return null;
        });

        if (message != null) { MessageBox.Show(message, LayoutHelpers.DialogTitle); return; }

        // Upali gumbe Zalijepi - to je ujedno i vizualna potvrda da je kopirano.
        FrameworkApplication.State.Activate(PositionClipboard.StateId);
      }
      catch (Exception ex)
      {
        MessageBox.Show(ex.ToString(), LayoutHelpers.DialogTitle + " - greska");
      }
    }
  }

  /// <summary>Zajednicki tijek za oba "Zalijepi" gumba.</summary>
  internal static class PasteCommand
  {
    public static async void Run(bool position, bool size)
    {
      try
      {
        if (!PositionClipboard.HasValue) return;

        var layoutView = LayoutView.Active;
        if (layoutView == null) { MessageBox.Show(LayoutHelpers.MsgNoLayout, LayoutHelpers.DialogTitle); return; }

        string message = await QueuedTask.Run(() =>
        {
          var layout = layoutView.Layout;
          var sel = layout.GetSelectedElements();
          if (sel == null || sel.Count == 0)
            return "Odaberi element(e) na koje se lijepi.";

          var page = layout.GetPage();
          double left   = LayoutHelpers.MmToPageUnits(PositionClipboard.LeftMm,   page);
          double top    = LayoutHelpers.MmToPageUnits(PositionClipboard.TopMm,    page);
          double width  = LayoutHelpers.MmToPageUnits(PositionClipboard.WidthMm,  page);
          double height = LayoutHelpers.MmToPageUnits(PositionClipboard.HeightMm, page);

          var failed = new List<string>();
          string opName = size ? "Paste Size" : "Paste Position";

          layout.OperationManager.CreateCompositeOperation(() =>
          {
            foreach (var el in sel)
            {
              try
              {
                if (size)     PositionApplier.ApplySize(el, width, height);
                if (position) PositionApplier.ApplyPosition(el, left, top);
              }
              catch (Exception)
              {
                // Neki elementi (npr. point text) ne podnose promjenu velicine.
                failed.Add(el.Name);
              }
            }
          }, opName);

          return failed.Count == 0
            ? null
            : "Nije uspjelo za: " + string.Join(", ", failed);
        });

        if (message != null) MessageBox.Show(message, LayoutHelpers.DialogTitle);
      }
      catch (Exception ex)
      {
        MessageBox.Show(ex.ToString(), LayoutHelpers.DialogTitle + " - greska");
      }
    }
  }

  /// <summary>Primjena pozicije / velicine na element. Zvati na MCT-u.</summary>
  internal static class PositionApplier
  {
    /// <summary>Pomakni element tako da mu gornji lijevi kut bude (left, top).</summary>
    public static void ApplyPosition(Element el, double left, double top)
    {
      var b = el.GetBounds(false);
      ElementMover.MoveBy(el, left - b.XMin, top - b.YMax);
    }

    /// <summary>
    /// Postavi sirinu i visinu, a gornji lijevi kut ostavi gdje je bio.
    /// Zakljucani omjer stranica privremeno otkljucamo - inace bi SetWidth
    /// sam promijenio i visinu pa bi SetHeight pokvario sirinu.
    /// </summary>
    public static void ApplySize(Element el, double width, double height)
    {
      var before = el.GetBounds(false);

      bool locked = el.GetLockedAspectRatio();
      if (locked) el.SetLockedAspectRatio(false);
      try
      {
        el.SetWidth(width);
        el.SetHeight(height);
      }
      finally
      {
        if (locked) el.SetLockedAspectRatio(true);
      }

      // Promjena velicine ide oko anchora elementa, pa vrati gornji lijevi kut.
      ApplyPosition(el, before.XMin, before.YMax);
    }
  }

  /// <summary>Zalijepi kopiranu poziciju na sve odabrane elemente.</summary>
  internal class PastePositionButton : Button
  {
    protected override void OnClick() => PasteCommand.Run(position: true, size: false);
  }

  /// <summary>Zalijepi kopiranu velicinu na sve odabrane elemente.</summary>
  internal class PasteSizeButton : Button
  {
    protected override void OnClick() => PasteCommand.Run(position: false, size: true);
  }

  /// <summary>
  /// Kvacica: prenosi li "Na sve layoute" i velicinu.
  ///
  /// Sami vodimo stanje i IsChecked postavljamo na svoju vrijednost, umjesto
  /// da citamo sto je Pro vec upisao. Tako je ispravno bez obzira okrece li
  /// Pro IsChecked prije ili poslije OnClick.
  /// </summary>
  internal class IncludeSizeCheckBox : CheckBox
  {
    public IncludeSizeCheckBox()
    {
      IsChecked = StackSettings.IncludeSize;
    }

    protected override void OnClick()
    {
      StackSettings.IncludeSize = !StackSettings.IncludeSize;
      IsChecked = StackSettings.IncludeSize;
    }
  }

  /// <summary>
  /// Primijeni poziciju odabranih elemenata na elemente ISTOG IMENA
  /// u svim ostalim layoutima projekta.
  ///
  /// Dvofazno: prvo samo prikupimo sto bi se promijenilo i pitamo korisnika,
  /// tek onda mijenjamo. Svaki layout ima vlastiti undo stog, pa svaki
  /// promijenjeni layout dobiva svoj undo korak.
  /// </summary>
  internal class ApplyToAllLayoutsButton : Button
  {
    private sealed class Source { public string Name; public double LeftMm, TopMm, WidthMm, HeightMm; }

    private sealed class Target { public Layout Layout; public Element Element; public Source Source; }

    protected override async void OnClick()
    {
      try
      {
        var layoutView = LayoutView.Active;
        if (layoutView == null) { MessageBox.Show(LayoutHelpers.MsgNoLayout, LayoutHelpers.DialogTitle); return; }

        // --- 1. faza: prikupljanje (nista se ne mijenja) ---
        string sourceLayoutName = null;
        var duplicates = new List<string>();
        var scanned = new List<string>();        // ostali layouti koje smo pregledali
        var sourceNames = new List<string>();

        var targets = await QueuedTask.Run(() =>
        {
          var src = layoutView.Layout;
          sourceLayoutName = src.Name;
          scanned.Clear(); sourceNames.Clear();
          var page = src.GetPage();

          var sel = src.GetSelectedElements();
          if (sel == null || sel.Count == 0) return null;

          // Po imenu se trazi u drugim layoutima, pa ime mora biti jedinstveno.
          var sources = new List<Source>();
          foreach (var g in sel.GroupBy(e => e.Name))
          {
            if (g.Count() > 1) duplicates.Add(g.Key);
            var b = g.First().GetBounds(false);
            sources.Add(new Source
            {
              Name     = g.Key,
              LeftMm   = LayoutHelpers.PageUnitsToMm(b.XMin,   page),
              TopMm    = LayoutHelpers.PageUnitsToMm(b.YMax,   page),
              WidthMm  = LayoutHelpers.PageUnitsToMm(b.Width,  page),
              HeightMm = LayoutHelpers.PageUnitsToMm(b.Height, page),
            });
            sourceNames.Add(g.Key);
          }

          var found = new List<Target>();
          foreach (var item in Project.Current.GetItems<LayoutProjectItem>())
          {
            var layout = item.GetLayout();
            if (layout == null || layout.URI == src.URI) continue;   // preskoci izvorni layout
            scanned.Add(layout.Name);

            foreach (var s in sources)
            {
              var el = LayoutHelpers.FindElementByName(layout, s.Name);
              if (el != null) found.Add(new Target { Layout = layout, Element = el, Source = s });
            }
          }
          return found;
        });

        if (targets == null)
        {
          MessageBox.Show("Odaberi element(e) cija se pozicija prenosi.", LayoutHelpers.DialogTitle);
          return;
        }
        if (targets.Count == 0)
        {
          string msg = scanned.Count == 0
            ? "Projekt nema drugih layouta osim ovog."
            : $"Ni u jednom od {scanned.Count} ostalih layouta nema elementa imena:\n"
              + $"  {string.Join(", ", sourceNames.Select(n => "\"" + n + "\""))}\n\n"
              + $"Pregledani layouti:\n  {string.Join("\n  ", scanned)}\n\n"
              + "Ime mora biti identicno (vidi Element panel > Name u svakom layoutu).";
          MessageBox.Show(msg, LayoutHelpers.DialogTitle);
          return;
        }

        // Procitamo jednom, da potvrda i primjena sigurno govore o istome.
        bool withSize = StackSettings.IncludeSize;
        string what = withSize ? "Pozicija i velicina" : "Pozicija";

        // --- potvrda ---
        var byLayout = targets.GroupBy(t => t.Layout.Name).OrderBy(g => g.Key).ToList();
        var sb = new StringBuilder();
        sb.AppendLine($"{what} iz layouta \"{sourceLayoutName}\" primijenit ce se na:");
        sb.AppendLine();
        foreach (var g in byLayout)
          sb.AppendLine($"  {g.Key}:  {string.Join(", ", g.Select(t => t.Source.Name))}");
        sb.AppendLine();
        sb.AppendLine($"Ukupno {targets.Count} element(a) u {byLayout.Count} layout(a).");
        if (duplicates.Count > 0)
          sb.AppendLine($"\nUpozorenje: vise odabranih elemenata ima isto ime ({string.Join(", ", duplicates)}) - koristi se prvi.");
        sb.AppendLine("\nNastaviti?");

        var answer = MessageBox.Show(sb.ToString(), LayoutHelpers.DialogTitle,
                                     MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;

        // --- 2. faza: primjena, jedan undo korak po layoutu ---
        var notMoved = await QueuedTask.Run(() =>
        {
          foreach (var g in targets.GroupBy(t => t.Layout))
          {
            var layout = g.Key;
            var page = layout.GetPage();
            layout.OperationManager.CreateCompositeOperation(() =>
            {
              foreach (var t in g)
              {
                try
                {
                  // Velicina prva: ApplySize ionako na kraju vraca gornji lijevi kut.
                  if (withSize)
                    PositionApplier.ApplySize(t.Element,
                      LayoutHelpers.MmToPageUnits(t.Source.WidthMm,  page),
                      LayoutHelpers.MmToPageUnits(t.Source.HeightMm, page));

                  PositionApplier.ApplyPosition(t.Element,
                    LayoutHelpers.MmToPageUnits(t.Source.LeftMm, page),
                    LayoutHelpers.MmToPageUnits(t.Source.TopMm,  page));
                }
                catch (Exception)
                {
                  // Npr. point text ne podnosi promjenu velicine. Ne rusi ostatak -
                  // provjera nize ionako prijavi sve sto nije sjelo na mjesto.
                }
              }
            }, $"Apply {(withSize ? "Position+Size" : "Position")} from {sourceLayoutName}");
          }

          // Provjera: je li element stvarno tamo gdje smo ga poslali?
          // Tolerancija 0.01 mm.
          var bad = new List<string>();
          foreach (var t in targets)
          {
            var page = t.Layout.GetPage();
            var b = t.Element.GetBounds(false);
            double leftMm = LayoutHelpers.PageUnitsToMm(b.XMin, page);
            double topMm  = LayoutHelpers.PageUnitsToMm(b.YMax, page);
            if (Math.Abs(leftMm - t.Source.LeftMm) > 0.01 || Math.Abs(topMm - t.Source.TopMm) > 0.01)
              bad.Add($"  {t.Layout.Name} / {t.Source.Name}: pozicija je ({leftMm:0.##}; {topMm:0.##}) mm, "
                    + $"trebala biti ({t.Source.LeftMm:0.##}; {t.Source.TopMm:0.##}) mm");

            if (!withSize) continue;
            double wMm = LayoutHelpers.PageUnitsToMm(b.Width,  page);
            double hMm = LayoutHelpers.PageUnitsToMm(b.Height, page);
            if (Math.Abs(wMm - t.Source.WidthMm) > 0.01 || Math.Abs(hMm - t.Source.HeightMm) > 0.01)
              bad.Add($"  {t.Layout.Name} / {t.Source.Name}: velicina je ({wMm:0.##} x {hMm:0.##}) mm, "
                    + $"trebala biti ({t.Source.WidthMm:0.##} x {t.Source.HeightMm:0.##}) mm");
          }
          return bad;
        });

        if (notMoved.Count == 0)
          MessageBox.Show($"{what} primijenjena i provjerena: {targets.Count} element(a) u {byLayout.Count} layout(a).",
                          LayoutHelpers.DialogTitle);
        else
          MessageBox.Show($"Nije sve sjelo na mjesto ({notMoved.Count} od {targets.Count} element(a)):\n\n"
                          + string.Join("\n", notMoved), LayoutHelpers.DialogTitle);
      }
      catch (Exception ex)
      {
        MessageBox.Show(ex.ToString(), LayoutHelpers.DialogTitle + " - greska");
      }
    }
  }
}
