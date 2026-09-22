using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using ArcGIS.Core.CIM;
using ArcGIS.Desktop.Core;
using ArcGIS.Desktop.Framework;
using ArcGIS.Desktop.Framework.Controls;
using ArcGIS.Desktop.Framework.Threading.Tasks;
using ArcGIS.Desktop.Layouts;
using Button = ArcGIS.Desktop.Framework.Contracts.Button;
using MessageBox = ArcGIS.Desktop.Framework.Dialogs.MessageBox;
using WpfButton = System.Windows.Controls.Button;
// CIM i WPF imaju tipove istog imena - odredujemo koji se misli.
using TextElement = ArcGIS.Desktop.Layouts.TextElement;
using Orientation = System.Windows.Controls.Orientation;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using VerticalAlignment = System.Windows.VerticalAlignment;

namespace StackAlignAddIn
{
  /// <summary>
  /// Citanje i postavljanje teksta u imenovanim tekstualnim poljima
  /// (NASLOV, VRIJEME) kroz sve layoute projekta.
  ///
  /// Tekst se mijenja preko CIM grafike (GetGraphic/SetGraphic) i dira se
  /// SAMO svojstvo Text - font, velicina, boja i anchor ostaju netaknuti.
  /// Podebljanje su Pro-ove oznake za formatiranje: &lt;BOL&gt;...&lt;/BOL&gt;.
  /// </summary>
  internal static class TextFieldService
  {
    /// <summary>Imena polja koja se uredjuju. Isti naziv mora postojati u layoutima.</summary>
    public static readonly string[] FieldNames = { "NASLOV", "VRIJEME" };

    /// <summary>Rezultat primjene za prikaz korisniku.</summary>
    internal sealed class ApplyReport
    {
      public readonly Dictionary<string, int> Changed = new();   // polje -> broj layouta
      public readonly List<string> Missing = new();              // "Layout: POLJE"
      public readonly List<string> NotText = new();              // "Layout: POLJE"
      public int LayoutCount;
    }

    /// <summary>
    /// Je li element tekst bilo koje vrste? Sve Pro-ove vrste teksta dijele
    /// baznu klasu CIMTextGraphicBase (u kojoj je svojstvo Text):
    ///   CIMTextGraphic          - point, curved, circle, ellipse, polygon... text
    ///   CIMParagraphTextGraphic - rectangle (paragraph) text
    /// Zato provjeravamo baznu klasu, a ne pojedinu vrstu. Zvati na MCT-u.
    /// </summary>
    private static bool TryGetText(Element el, out GraphicElement graphicElement, out CIMTextGraphicBase graphic)
    {
      graphicElement = el as GraphicElement;
      graphic = graphicElement?.GetGraphic() as CIMTextGraphicBase;
      return graphic != null;
    }

    /// <summary>
    /// Procitaj trenutni tekst polja. Prvo iz preferiranog layouta (aktivnog),
    /// a za polja kojih tamo nema - iz prvog layouta koji ih ima. Zvati na MCT-u.
    /// </summary>
    public static Dictionary<string, string> Read(Layout preferred)
    {
      var result = new Dictionary<string, string>();

      IEnumerable<Layout> Layouts()
      {
        if (preferred != null) yield return preferred;
        foreach (var item in Project.Current.GetItems<LayoutProjectItem>())
        {
          var l = item.GetLayout();
          if (l != null) yield return l;
        }
      }

      foreach (var layout in Layouts())
      {
        foreach (var name in FieldNames)
        {
          if (result.ContainsKey(name)) continue;
          if (TryGetText(LayoutHelpers.FindElementByName(layout, name), out _, out var g))
            result[name] = g.Text ?? string.Empty;
        }
        if (result.Count == FieldNames.Length) break;
      }
      return result;
    }

    /// <summary>
    /// Postavi tekst u svim layoutima. Prazna vrijednost = polje se ne dira.
    /// Svaki layout dobiva jedan undo korak. Zvati na MCT-u.
    /// </summary>
    public static ApplyReport ApplyToAll(IReadOnlyDictionary<string, string> texts)
    {
      var report = new ApplyReport();
      var toApply = texts.Where(kv => !string.IsNullOrEmpty(kv.Value)).ToList();
      if (toApply.Count == 0) return report;

      foreach (var item in Project.Current.GetItems<LayoutProjectItem>())
      {
        var layout = item.GetLayout();
        if (layout == null) continue;
        report.LayoutCount++;

        // Prvo pronadji sve, pa tek onda jedna operacija za cijeli layout.
        var edits = new List<(GraphicElement Element, string Name, string Text)>();
        foreach (var (name, text) in toApply)
        {
          var el = LayoutHelpers.FindElementByName(layout, name);
          if (el == null)                            { report.Missing.Add($"{layout.Name}: {name}"); continue; }
          if (!TryGetText(el, out var ge, out _))    { report.NotText.Add($"{layout.Name}: {name}"); continue; }
          edits.Add((ge, name, text));
        }
        if (edits.Count == 0) continue;

        layout.OperationManager.CreateCompositeOperation(() =>
        {
          foreach (var (ge, name, text) in edits)
          {
            // Svjeza grafika neposredno prije izmjene; mijenja se samo Text.
            if (ge.GetGraphic() is not CIMTextGraphicBase g) { report.NotText.Add($"{layout.Name}: {name}"); continue; }
            g.Text = text;
            ge.SetGraphic(g);
            report.Changed[name] = report.Changed.TryGetValue(name, out int n) ? n + 1 : 1;
          }
        }, "Set " + string.Join(" / ", edits.Select(e => e.Name)));
      }
      return report;
    }
  }

  /// <summary>Gumb u ribbonu: otvara prozor za uredjivanje teksta.</summary>
  internal class EditTextFieldsButton : Button
  {
    protected override async void OnClick()
    {
      try
      {
        if (Project.Current == null) return;

        // Predpopuni polja trenutnim tekstom (aktivni layout ima prednost).
        var active = LayoutView.Active?.Layout;
        var current = await QueuedTask.Run(() => TextFieldService.Read(active));

        var window = new TextFieldsWindow(current)
        {
          Owner = FrameworkApplication.Current.MainWindow,
          WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        window.ShowDialog();
      }
      catch (Exception ex)
      {
        MessageBox.Show(ex.ToString(), LayoutHelpers.DialogTitle + " - greska");
      }
    }
  }

  /// <summary>
  /// Prozor s po jednim viserednim poljem za svaki tekst, gumbom B za
  /// podebljanje i zivim pregledom. Sagradjen u kodu (bez XAML-a); kontrole
  /// dobivaju Pro-ov izgled jer Pro definira stilove na razini aplikacije.
  /// </summary>
  internal class TextFieldsWindow : ProWindow
  {
    private readonly Dictionary<string, TextBox> _boxes = new();
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    private readonly WpfButton _apply;

    public TextFieldsWindow(IReadOnlyDictionary<string, string> initial)
    {
      Title = "Tekstovi u svim layoutima";
      Width = 560;
      SizeToContent = SizeToContent.Height;
      ResizeMode = ResizeMode.NoResize;

      var root = new StackPanel { Margin = new Thickness(12) };

      foreach (var name in TextFieldService.FieldNames)
      {
        initial.TryGetValue(name, out string text);
        root.Children.Add(BuildField(name, text ?? string.Empty));
      }

      root.Children.Add(new TextBlock
      {
        Text = "Enter = novi red.  Oznaci dio teksta pa B (ili Ctrl+B) = podebljano.  "
             + "Prazno polje se ne mijenja.",
        Opacity = 0.7,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 4, 0, 0),
      });

      root.Children.Add(_status);

      _apply = new WpfButton { Content = "Primijeni na sve layoute", Padding = new Thickness(12, 4, 12, 4), IsDefault = false };
      _apply.Click += async (_, __) => await ApplyAsync();

      var close = new WpfButton { Content = "Zatvori", Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
      close.Click += (_, __) => Close();

      var buttons = new StackPanel
      {
        Orientation = Orientation.Horizontal,
        HorizontalAlignment = HorizontalAlignment.Right,
        Margin = new Thickness(0, 12, 0, 0),
      };
      buttons.Children.Add(_apply);
      buttons.Children.Add(close);
      root.Children.Add(buttons);

      Content = root;
    }

    /// <summary>Naslov + gumb B, visereno polje i pregled za jedno polje.</summary>
    private UIElement BuildField(string name, string text)
    {
      var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };

      var header = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
      var bold = new WpfButton
      {
        Content = "B",
        FontWeight = FontWeights.Bold,
        Width = 28,
        ToolTip = "Podebljaj oznaceni tekst (Ctrl+B)",
      };
      DockPanel.SetDock(bold, Dock.Right);
      header.Children.Add(bold);
      header.Children.Add(new TextBlock { Text = name, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
      panel.Children.Add(header);

      var box = new TextBox
      {
        Text = text,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
        MinHeight = 60,
        MaxHeight = 160,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
      };
      _boxes[name] = box;
      panel.Children.Add(box);

      var preview = new TextBlock { TextWrapping = TextWrapping.Wrap };
      panel.Children.Add(new Border
      {
        BorderThickness = new Thickness(1),
        BorderBrush = SystemColors.ControlDarkBrush,
        Padding = new Thickness(6, 4, 6, 4),
        Margin = new Thickness(0, 4, 0, 0),
        Child = preview,
      });

      bold.Click += (_, __) => WrapBold(box);
      box.PreviewKeyDown += (_, e) =>
      {
        if (e.Key == Key.B && Keyboard.Modifiers == ModifierKeys.Control) { WrapBold(box); e.Handled = true; }
      };
      box.TextChanged += (_, __) => RenderPreview(preview, box.Text);
      RenderPreview(preview, box.Text);

      return panel;
    }

    /// <summary>Omotaj oznaceni tekst u &lt;BOL&gt;...&lt;/BOL&gt;; bez oznake umetni prazan par.</summary>
    private static void WrapBold(TextBox box)
    {
      int start = box.SelectionStart;
      string sel = box.SelectedText;
      box.SelectedText = "<BOL>" + sel + "</BOL>";
      // Kursor iza oznacenog, odnosno unutar praznog para.
      box.SelectionLength = 0;
      box.CaretIndex = sel.Length == 0 ? start + 5 : start + 5 + sel.Length + 6;
      box.Focus();
    }

    private static readonly Regex BoldTags = new("(</?BOL>)", RegexOptions.IgnoreCase);

    /// <summary>Pregled: &lt;BOL&gt; dijelovi podebljani, novi redovi kao prijelomi.</summary>
    private static void RenderPreview(TextBlock target, string text)
    {
      target.Inlines.Clear();
      bool isBold = false;
      foreach (var part in BoldTags.Split(text ?? string.Empty))
      {
        if (part.Equals("<BOL>", StringComparison.OrdinalIgnoreCase))  { isBold = true;  continue; }
        if (part.Equals("</BOL>", StringComparison.OrdinalIgnoreCase)) { isBold = false; continue; }

        var lines = part.Replace("\r\n", "\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
          if (i > 0) target.Inlines.Add(new LineBreak());
          if (lines[i].Length > 0)
            target.Inlines.Add(new Run(lines[i]) { FontWeight = isBold ? FontWeights.Bold : FontWeights.Normal });
        }
      }
    }

    private async Task ApplyAsync()
    {
      _apply.IsEnabled = false;
      _status.Text = "Primjenjujem...";
      try
      {
        var texts = _boxes.ToDictionary(kv => kv.Key, kv => kv.Value.Text);
        var report = await QueuedTask.Run(() => TextFieldService.ApplyToAll(texts));
        _status.Text = Describe(report);
      }
      catch (Exception ex)
      {
        _status.Text = "Greska: " + ex.Message;
      }
      finally
      {
        _apply.IsEnabled = true;
      }
    }

    private static string Describe(TextFieldService.ApplyReport r)
    {
      if (r.Changed.Count == 0 && r.Missing.Count == 0 && r.NotText.Count == 0)
        return "Nista za primijeniti - sva polja su prazna.";

      var sb = new StringBuilder();
      foreach (var name in TextFieldService.FieldNames)
        if (r.Changed.TryGetValue(name, out int n))
          sb.AppendLine($"{name}: promijenjeno u {n} od {r.LayoutCount} layout(a).");
      if (r.Missing.Count > 0)
        sb.AppendLine("Polje ne postoji u: " + string.Join("; ", r.Missing));
      if (r.NotText.Count > 0)
        sb.AppendLine("Nije tekstualni element: " + string.Join("; ", r.NotText));
      return sb.ToString().TrimEnd();
    }
  }
}
