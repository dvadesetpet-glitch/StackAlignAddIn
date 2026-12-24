# Stack Tools — ArcGIS Pro Add-In

Alati za rad s elementima u layoutu ArcGIS Pro. Svi su na jednom mjestu, u tabu **Layout Tools**.

**Potrebno:** ArcGIS Pro **3.7**

## Instalacija

1. Preuzmi najnoviji `StackAlignAddIn-v*.esriAddinX` sa stranice [Releases](../../releases).
2. Dvoklikni datoteku, pa u prozoru koji se otvori klikni **Install Add-In**.
3. Pokreni (ili ponovno pokreni) ArcGIS Pro.
4. Otvori layout. Tab **Layout Tools** pojavljuje se u ribbonu.

Ako Pro upozori da add-in nije potpisan, potvrdi učitavanje. Kad Pro to traži: **Project → Add-In Manager → Options →** dopusti učitavanje add-ina koje nisu potpisali poznati izdavači.

**Deinstalacija:** Project → Add-In Manager → Stack Tools → Delete this add-in.

## Alati

| Grupa | Alat | Što radi |
|---|---|---|
| **Stack** | Složi okomito | Slaže odabrane elemente odozgo prema dolje. Pomiče ih samo po visini, vodoravni položaj ostaje. |
| | Složi vodoravno | Slaže odabrane elemente slijeva nadesno. Pomiče ih samo vodoravno, visina ostaje. |
| | Rešetka | Slaže odabrane elemente u mrežu od N stupaca, redom čitanja. |
| | Razmak / Stupci | Razmak u mm i broj stupaca. Promjena se odmah vidi na ekranu, a cijelo slaganje se poništava jednim Ctrl+Z. |
| **Align** | Left, Center, Right, Top, Middle, Bottom, Align to Page | Pro-ove ugrađene naredbe za poravnanje. |
| **Distribute** | Horizontal / Vertical Spacing / Centers | Pro-ove ugrađene naredbe za jednake razmake. |
| **Size** | Make Same Size / Width / Height, Fit to Margins… | Pro-ove ugrađene naredbe za veličinu. |
| **Pozicija** | Kopiraj svojstva | Pamti poziciju i veličinu jednog elementa (u mm). |
| | Zalijepi poziciju / veličinu | Primjenjuje zapamćenu poziciju ili veličinu na odabrane elemente, i u drugom layoutu. |
| | Na sve layoute | Poziciju odabranih elemenata primjenjuje na elemente **istog imena** u svim layoutima projekta. Prije primjene traži potvrdu. |
| | i veličinu (kvačica) | Uključeno: uz poziciju se prenosi i širina i visina. Zadano je isključeno. |
| **Izvoz** | Svi u PDF | Svaki layout u zasebni PDF (300 dpi), imenovan po layoutu. Map series ide sa svim stranicama u jedan PDF. |
| **Tekstovi** | NASLOV / VRIJEME | Upis teksta s prijelomima reda i podebljanim dijelovima (**B** ili Ctrl+B). Tekst se primjenjuje na polja `NASLOV` i `VRIJEME` u svim layoutima. |
| **Dijagnostika** | Dijagnostika | Ispisuje page units, odabrane elemente i postavke. Ništa ne mijenja. Korisno pri prijavi problema. |

### Napomene

- **Na sve layoute** i **Tekstovi** traže elemente **po imenu**, kako piše u Element panelu → Name. Ime mora biti identično u svim layoutima.
- **Tekstovi** radi sa svim vrstama teksta (point, rectangle, curved…). Mijenja se samo sadržaj, a font, veličina i pozicija ostaju isti.
- Promjene koje zahvaćaju više layouta imaju **zaseban undo u svakom layoutu**.
- Razmak i broj stupaca pamte se između sesija, u `%AppData%\StackAlignAddIn\settings.json`.

## Build (za razvoj)

Potrebni su Visual Studio 2022 ili noviji (s MSBuild-om za .NET desktop) i .NET 10 SDK. ArcGIS Pro SDK VSIX ekstenzija **nije** potrebna, jer reference dolaze iz NuGet paketa `Esri.ArcGISPro.Extensions30`.

```
"C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe" StackAlignAddIn.csproj -t:Restore,Build -p:Configuration=Release
```

- Treba koristiti `MSBuild.exe`, **ne** `dotnet build`, jer Esrijevi build taskovi ne rade pod .NET Core MSBuild-om.
- Build sam instalira add-in u `Documents\ArcGIS\AddIns\ArcGISPro\{GUID}\`. Nakon builda treba ponovno pokrenuti Pro.
- Paket za dijeljenje nastaje u `bin\Release\net10.0-windows\StackAlignAddIn.esriAddinX`.
