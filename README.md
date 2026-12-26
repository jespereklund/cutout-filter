# Cutout

Cutout er en Windows-app, der forenkler billeder til ensfarvede flader med skarpe kanter. Effekten minder om udklip i farvet papir. Filteret er inspireret af Cutout i Adobe Photoshop og bruger sin egen algoritme, så resultatet kan afvige fra Photoshops.

Appen er lavet med **vibe coding med ChatGPT**. Funktionerne er udviklet og justeret gennem en dialog om, hvordan filteret skal se ud, og hvordan appen skal fungere.

## Sådan bruger du appen

1. Start `Cutout.exe`. Hvis du har hentet kildekoden, skal du først [kompilere appen](#kompilering).
2. Vælg et billede i startdialogen, eller træk en JPG-, PNG-, BMP- eller TIFF-fil ind i vinduet.
3. Juster skyderne, og følg ændringerne i forhåndsvisningen. Hold mellemrum nede for at se originalen.
4. Klik på **OK – Anvend filter**. Du kan fortsat justere indstillingerne i hovedvinduet.
5. Vælg **Gem som PNG** (`Ctrl+S`) for at gemme resultatet i originalens opløsning med bevaret gennemsigtighed.

| Indstilling | Interval | Virkning |
| --- | --- | --- |
| Antal niveauer | 2–8 | Bestemmer det maksimale antal farver i resultatet. |
| Kantforenkling | 0–10 | Højere værdier samler små detaljer i større flader. |
| Kantpræcision | 1–3 | Højere værdier bevarer flere detaljer langs kanterne. |

Under **Brugte farver** kan du se en farveprøve, en præcis hex-kode og et CSS-farvenavn for hver farve i resultatet. Tegnet ≈ betyder, at navnet er det nærmeste match.

## Kompilering

Du skal bruge 64-bit Windows, Windows PowerShell og .NET Framework 4.x med WPF og C#-compileren `csc.exe`. Byggescriptet bruger compileren i `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319`. Der er ingen eksterne pakker at hente.

Luk en eventuel kørende kopi af Cutout, så Windows kan overskrive programfilen. Åbn PowerShell i projektmappen, hvor `build.ps1` ligger, og kør følgende kommando.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

`Bypass` gælder kun for den PowerShell-proces, der kører byggescriptet. Scriptet kompilerer C#-filerne og indlejrer brugerfladen fra `Main.xaml` i `Cutout.exe`. Programfilen ligger i projektmappen og er udeladt fra Git via `.gitignore`.

Start appen fra samme mappe.

```powershell
.\Cutout.exe
```

## Automatiske tests

Kør de indbyggede tests fra PowerShell. En afslutningskode på `0` betyder, at alle tests bestod.

```powershell
.\Cutout.exe --test | Out-Null
$LASTEXITCODE
```

## Kildekode

| Fil | Indhold |
| --- | --- |
| `App.cs` | Vinduer, brugerhandlinger, billedfiler, farveliste og tests |
| `Filter.cs` | Farvevalg, forenkling af flader og behandling af kanter |
| `Main.xaml` | WPF-brugerfladens layout og udseende |
| `build.ps1` | PowerShell-script til kompilering |
