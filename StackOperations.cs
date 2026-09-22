using System;
using System.Collections.Generic;
using System.Linq;
using ArcGIS.Core.Geometry;
using ArcGIS.Desktop.Layouts;

namespace StackAlignAddIn
{
  /// <summary>Nacin slaganja.</summary>
  internal enum StackMode
  {
    /// <summary>Odozgo prema dolje.</summary>
    Vertical,
    /// <summary>Slijeva nadesno.</summary>
    Horizontal,
    /// <summary>Resetka od N stupaca, redom citanja.</summary>
    Grid
  }

  /// <summary>Slaganje odabranih elemenata rub-na-rub sa zadanim razmakom.</summary>
  internal static class StackOperations
  {
    /// <summary>Imena operacija na undo stogu (vidljiva u Pro-ovoj Undo listi).</summary>
    public static string OperationName(StackMode mode) => mode switch
    {
      StackMode.Vertical   => "Stack Vertical",
      StackMode.Horizontal => "Stack Horizontal",
      _                    => "Stack Grid",
    };

    /// <summary>
    /// Izvrsi slaganje. Mora se zvati unutar QueuedTask-a (MCT).
    /// Vraca null ako je sve proslo, inace tekst poruke za korisnika.
    /// </summary>
    public static string Execute(Layout layout, StackMode mode, double gapMm, int columns)
    {
      var selection = layout.GetSelectedElements();
      if (selection == null || selection.Count < 2)
        return LayoutHelpers.MsgTooFewSel;

      double gap = LayoutHelpers.MmToPageUnits(gapMm, layout.GetPage());

      // Bounds citamo JEDNOM, prije ikakvog pomicanja - inace bi se
      // racunica oslanjala na pozicije koje sami usput mijenjamo.
      var items = selection
        .Select(e => new Item { Element = e, Bounds = e.GetBounds(false) })
        .ToList();

      switch (mode)
      {
        case StackMode.Vertical:   PlanVertical(items, gap);            break;
        case StackMode.Horizontal: PlanHorizontal(items, gap);          break;
        default:                   PlanGrid(items, gap, columns);       break;
      }

      // Sve unutar jedne kompozitne operacije => jedan Ctrl+Z vraca cijelo slaganje.
      layout.OperationManager.CreateCompositeOperation(() =>
      {
        foreach (var it in items)
          ElementMover.MoveBy(it.Element, it.Dx, it.Dy);
      }, OperationName(mode));

      return null;
    }

    // ------------------------------------------------------------------
    // Planiranje: svaka metoda samo izracuna Dx/Dy za svaki element.
    //
    // Sve tri su idempotentne - rezultat ovisi o velicinama elemenata i
    // krajnjim rubovima selekcije, ne o trenutnim pozicijama. Ponovno
    // pokretanje s drugim razmakom daje isti raspored, samo drugih rupa.
    // Na tome pociva zivi prikaz iz spinnera.
    // ------------------------------------------------------------------

    /// <summary>Odozgo prema dolje; X na lijevi rub najljevljeg elementa.</summary>
    private static void PlanVertical(List<Item> items, double gap)
    {
      // Najvisi prvi; izjednaceni slijeva nadesno.
      var ordered = items.OrderByDescending(i => Key(i.Bounds.YMax))
                         .ThenBy(i => Key(i.Bounds.XMin))
                         .ToList();

      double align  = items.Min(i => i.Bounds.XMin);
      double cursor = ordered[0].Bounds.YMax;

      foreach (var it in ordered)
      {
        it.Dx = align  - it.Bounds.XMin;
        it.Dy = cursor - it.Bounds.YMax;
        cursor -= it.Bounds.Height + gap;     // dolje je manji Y
      }
    }

    /// <summary>Slijeva nadesno; Y na gornji rub najviseg elementa.</summary>
    private static void PlanHorizontal(List<Item> items, double gap)
    {
      // Najljevlji prvi; izjednaceni od najviseg prema najnizem.
      var ordered = items.OrderBy(i => Key(i.Bounds.XMin))
                         .ThenByDescending(i => Key(i.Bounds.YMax))
                         .ToList();

      double align  = items.Max(i => i.Bounds.YMax);
      double cursor = ordered[0].Bounds.XMin;

      foreach (var it in ordered)
      {
        it.Dx = cursor - it.Bounds.XMin;
        it.Dy = align  - it.Bounds.YMax;
        cursor += it.Bounds.Width + gap;      // desno je veci X
      }
    }

    /// <summary>
    /// Resetka od N stupaca. Elementi idu redom citanja (red po red,
    /// slijeva nadesno). Sirina stupca = najsiri element u tom stupcu,
    /// visina reda = najvisi element u tom redu. Svaki element sjeda u
    /// gornji lijevi kut svoje celije. Ishodiste resetke je gornji lijevi
    /// kut cijele selekcije.
    /// </summary>
    private static void PlanGrid(List<Item> items, double gap, int columns)
    {
      var ordered = items.OrderByDescending(i => Key(i.Bounds.YMax))
                         .ThenBy(i => Key(i.Bounds.XMin))
                         .ToList();

      int n    = ordered.Count;
      int cols = Math.Max(1, Math.Min(columns, n));
      int rows = (n + cols - 1) / cols;

      var colWidth  = new double[cols];
      var rowHeight = new double[rows];
      for (int k = 0; k < n; k++)
      {
        int r = k / cols, c = k % cols;
        colWidth[c]  = Math.Max(colWidth[c],  ordered[k].Bounds.Width);
        rowHeight[r] = Math.Max(rowHeight[r], ordered[k].Bounds.Height);
      }

      // Lijevi rub svakog stupca i gornji rub svakog reda.
      double originX = items.Min(i => i.Bounds.XMin);
      double originY = items.Max(i => i.Bounds.YMax);

      var colLeft = new double[cols];
      colLeft[0] = originX;
      for (int c = 1; c < cols; c++)
        colLeft[c] = colLeft[c - 1] + colWidth[c - 1] + gap;

      var rowTop = new double[rows];
      rowTop[0] = originY;
      for (int r = 1; r < rows; r++)
        rowTop[r] = rowTop[r - 1] - rowHeight[r - 1] - gap;

      for (int k = 0; k < n; k++)
      {
        var it = ordered[k];
        it.Dx = colLeft[k % cols] - it.Bounds.XMin;
        it.Dy = rowTop[k / cols]  - it.Bounds.YMax;
      }
    }

    /// <summary>
    /// Kljuc za sortiranje, zaokruzen na 0.001 page units.
    /// Bez toga bi elementi koje smo vec poravnali (isti YMax do na
    /// 1e-12 zbog floating pointa) mogli promijeniti redoslijed pri
    /// ponovnom pokretanju - i idempotentnost bi pukla.
    /// </summary>
    private static double Key(double v) => Math.Round(v, 3);

    private sealed class Item
    {
      public Element Element;
      public Envelope Bounds;
      public double Dx, Dy;
    }
  }
}
