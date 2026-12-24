using System;
using System.Linq;
using System.Text;
using ArcGIS.Desktop.Framework.Contracts;
using ArcGIS.Desktop.Framework.Dialogs;
using ArcGIS.Desktop.Framework.Threading.Tasks;
using ArcGIS.Desktop.Layouts;

namespace StackAlignAddIn
{
  /// <summary>
  /// FAZA 1 - dijagnosticko dugme. Dvije svrhe:
  ///  1) dokazuje da lanac build -> .esriAddinX -> RegisterAddIn -> ribbon radi;
  ///  2) odgovara na Spike pitanja: koje su page units, sto vraca
  ///     GetSelectedElements() i kako izgleda GroupElement u selekciji.
  /// Brise se / zamjenjuje u Fazi 4.
  /// </summary>
  internal class PingButton : Button
  {
    protected override async void OnClick()
    {
      try
      {
        // LayoutView.Active je != null samo ako je layout trenutno aktivan pogled.
        var layoutView = LayoutView.Active;
        if (layoutView == null)
        {
          MessageBox.Show("Otvori layout prvo.", "Stack Tools");
          return;
        }

        string report = await QueuedTask.Run(() =>
        {
          var layout = layoutView.Layout;
          var page = layout.GetPage();
          var selection = layout.GetSelectedElements();   // selekcija je na Layout, ne LayoutView

          var sb = new StringBuilder();
          sb.AppendLine($"Layout:      {layout.Name}");
          sb.AppendLine($"Page units:  {page.Units}");
          sb.AppendLine($"Page:        {page.Width} x {page.Height}");
          sb.AppendLine($"Odabrano:    {selection.Count} element(a)");
          sb.AppendLine($"Razmak:      {StackSettings.GapMm} mm  "
                      + $"-> {LayoutHelpers.MmToPageUnits(StackSettings.GapMm, page)} page units");
          sb.AppendLine($"Stupci:      {StackSettings.Columns}");
          sb.AppendLine($"I velicinu:  {StackSettings.IncludeSize}");
          sb.AppendLine($"Zadnje:      {StackSettings.LastMode?.ToString() ?? "-"}");
          sb.AppendLine();

          foreach (var el in selection)
          {
            var b = el.GetBounds(false);   // false = nerotirani bounds
            sb.AppendLine($"- {el.Name}  [{el.GetType().Name}]");
            sb.AppendLine($"    X={b.XMin:0.###}..{b.XMax:0.###}  Y={b.YMin:0.###}..{b.YMax:0.###}");

            // Grupe su kljucne za nas - zanima nas imaju li djecu i koliko.
            if (el is GroupElement grp)
            {
              sb.AppendLine($"    GRUPA, izravne djece: {grp.Elements.Count}, "
                          + $"ukupno ugnijezdeno: {grp.GetElementsAsFlattenedList().Count}");
            }
          }

          return sb.ToString();
        });

        MessageBox.Show(report, "Stack Tools - dijagnostika");
      }
      catch (Exception ex)
      {
        MessageBox.Show(ex.ToString(), "Stack Tools - greska");
      }
    }
  }
}
