using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ArcGIS.Desktop.Framework;
using ArcGIS.Desktop.Framework.Contracts;
using ArcGIS.Desktop.Framework.Dialogs;
using ArcGIS.Desktop.Framework.Threading.Tasks;
using ArcGIS.Desktop.Layouts;

namespace StackAlignAddIn
{
  /// <summary>
  /// Pokrece slaganje - s gumba i uzivo iz spinnera - i brine o undo stogu.
  ///
  /// Undo: zivi prikaz bi inace ostavio po jedan undo korak za svaki klik
  /// strelice. Zato, prije svakog zivog ponavljanja, ako je na vrhu undo
  /// stoga upravo nasa zadnja operacija nad istom selekcijom, nju prvo
  /// ponistimo pa slozimo iznova. Na stogu tako ostaje JEDAN korak, a
  /// Ctrl+Z vraca elemente tamo gdje su bili prije klika na gumb.
  ///
  /// Ako je korisnik u meduvremenu napravio nesto drugo ili promijenio
  /// selekciju, ne stapamo nista - tudu operaciju ne smijemo ponistiti.
  /// </summary>
  internal static class StackRunner
  {
    /// <summary>Nasa zadnja operacija na undo stogu (kandidat za zamjenu).</summary>
    private static Operation _lastOp;
    private static OperationManager _lastOpManager;
    /// <summary>Potpis selekcije nad kojom je _lastOp napravljen.</summary>
    private static string _lastSelection;

    // Spinner moze okinuti brze nego sto slaganje zavrsi. Sve se ovdje
    // izvrsava na UI threadu, pa su obicne zastavice dovoljne: dok traje
    // jedno osvjezavanje, sljedece samo zabiljezimo i odradimo na kraju.
    private static bool _busy;
    private static bool _pending;

    /// <summary>Klik na gumb: uvijek nova operacija, s porukama korisniku.</summary>
    public static async void RunFromButton(StackMode mode)
    {
      try
      {
        // LayoutView.Active je != null samo kad je layout stvarno aktivan pogled.
        var layoutView = LayoutView.Active;
        if (layoutView == null)
        {
          MessageBox.Show(LayoutHelpers.MsgNoLayout, LayoutHelpers.DialogTitle);
          return;
        }

        string message = await RunCore(layoutView.Layout, mode, mergeWithLast: false);
        if (message != null)
        {
          MessageBox.Show(message, LayoutHelpers.DialogTitle);
          return;
        }

        // Uspjeh -> spinneri od sada mogu uzivo ponavljati ovaj nacin slaganja.
        StackSettings.LastMode = mode;
      }
      catch (Exception ex)
      {
        MessageBox.Show(ex.ToString(), LayoutHelpers.DialogTitle + " - greska");
      }
    }

    /// <summary>
    /// Zivo ponavljanje zadnjeg slaganja s trenutnim postavkama.
    /// Namjerno tiho - vrtnja spinnera ne smije bombardirati porukama.
    /// </summary>
    public static async void RefreshLive()
    {
      if (_busy) { _pending = true; return; }
      _busy = true;
      try
      {
        do
        {
          _pending = false;

          var mode = StackSettings.LastMode;
          if (mode == null) break;               // korisnik jos nije nista slozio

          var layoutView = LayoutView.Active;
          if (layoutView == null) break;

          await RunCore(layoutView.Layout, mode.Value, mergeWithLast: true);
        }
        while (_pending);
      }
      catch
      {
        // Namjerno tiho: ovo je samo osvjezavanje prikaza.
      }
      finally
      {
        _busy = false;
      }
    }

    private static async Task<string> RunCore(Layout layout, StackMode mode, bool mergeWithLast)
    {
      var om = layout.OperationManager;

      string selection = await QueuedTask.Run(() => SelectionSignature(layout));

      // Stapanje: ponisti nasu prethodnu operaciju ako je jos na vrhu.
      if (mergeWithLast && selection == _lastSelection && IsOurOperationOnTop(om))
        await om.UndoAsync(_lastOp.Category);

      double gap  = StackSettings.GapMm;
      int columns = StackSettings.Columns;
      HashSet<Operation> before = null;

      string message = await QueuedTask.Run(() =>
      {
        before = new HashSet<Operation>(om.FindUndoOperations(o => true));
        return StackOperations.Execute(layout, mode, gap, columns);
      });

      if (message == null)
      {
        // Nova operacija je ona koje prije nije bilo na stogu.
        _lastOp = om.FindUndoOperations(o => !before.Contains(o)).FirstOrDefault();
        _lastOpManager = om;
        _lastSelection = selection;
      }
      return message;
    }

    /// <summary>Je li nasa zadnja operacija jos uvijek na vrhu svoje kategorije?</summary>
    private static bool IsOurOperationOnTop(OperationManager om)
    {
      if (_lastOp == null || !ReferenceEquals(om, _lastOpManager)) return false;
      if (string.IsNullOrEmpty(_lastOp.Category)) return false;   // ne znamo sigurno -> ne diraj
      return ReferenceEquals(om.PeekUndo(_lastOp.Category), _lastOp);
    }

    /// <summary>Potpis selekcije: sortirana imena elemenata.</summary>
    private static string SelectionSignature(Layout layout)
    {
      var sel = layout.GetSelectedElements();
      if (sel == null) return string.Empty;
      return string.Join("|", sel.Select(e => e.Name).OrderBy(n => n, StringComparer.Ordinal));
    }
  }

  /// <summary>Slozi odabrane elemente odozgo prema dolje.</summary>
  internal class StackVerticalButton : Button
  {
    protected override void OnClick() => StackRunner.RunFromButton(StackMode.Vertical);
  }

  /// <summary>Slozi odabrane elemente slijeva nadesno.</summary>
  internal class StackHorizontalButton : Button
  {
    protected override void OnClick() => StackRunner.RunFromButton(StackMode.Horizontal);
  }

  /// <summary>Slozi odabrane elemente u resetku od N stupaca.</summary>
  internal class StackGridButton : Button
  {
    protected override void OnClick() => StackRunner.RunFromButton(StackMode.Grid);
  }

  /// <summary>
  /// Spinner za razmak u milimetrima.
  ///
  /// Zasto ni EditBox ni ComboBox: oboje proslijede upisanu vrijednost tek na
  /// Enter. Spinner javlja svaku promjenu preko OnValueChanged, pa strelice
  /// (i kotacic misa) djeluju odmah - i mozemo odmah ponoviti slaganje,
  /// sto daje zivi prikaz razmaka na ekranu.
  /// </summary>
  internal class GapSpinner : Spinner
  {
    public GapSpinner()
    {
      StackSettings.Load();
      Value = StackSettings.GapMm;
    }

    protected override void OnValueChanged(double? value)
    {
      if (value == null || value.Value < 0) return;

      StackSettings.GapMm = value.Value;

      // Razmak vrijedi za sve nacine slaganja.
      StackRunner.RefreshLive();
    }
  }

  /// <summary>Spinner za broj stupaca resetke.</summary>
  internal class ColumnsSpinner : Spinner
  {
    public ColumnsSpinner()
    {
      StackSettings.Load();
      Value = StackSettings.Columns;
    }

    protected override void OnValueChanged(double? value)
    {
      if (value == null) return;

      int cols = (int)Math.Round(value.Value);
      if (cols < 1) return;

      StackSettings.Columns = cols;

      // Stupci imaju smisla samo za resetku - okomito/vodoravno ne diramo.
      if (StackSettings.LastMode == StackMode.Grid)
        StackRunner.RefreshLive();
    }
  }
}
