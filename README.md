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
| Antal niveauer | 2–20 | Bestemmer det maksimale antal farver i resultatet. |
| Kantforenkling | 0–10 | Højere værdier samler små detaljer i større flader. |
| Kantpræcision | 1–3 | Højere værdier bevarer flere detaljer langs kanterne. |

**Kantforenkling** og **Kantpræcision** kan justeres trinløst. Brug piletasterne til at ændre værdien med 0,01 ad gangen.

Paletten er som standard foldet sammen. Klik på **Brugte farver** for at folde den ud eller sammen. For hver farve kan du se en farveprøve, en præcis hex-kode og et CSS-farvenavn for hver farve i resultatet. Tegnet ≈ betyder, at navnet er det nærmeste match. Klik på en farvekode for at kopiere den til udklipsholderen med `#` foran, fx `#FF0000`.

## Kontur

Sæt flueben i **Kontur** ved siden af **BW** for at tegne en tre pixels bred, helt hvid streg (#FFFFFF) mellem felterne på sort baggrund. Gennemsigtige områder får også sort baggrund. Stregbredden gælder i billedets originale opløsning.

Fjern fluebenet i **Kontur** for at redigere dine farver. Skiftet bevarer paletten og BW-indstillingen.

## Numbers

Slå **Numbers** til for at sætte et lille tal på hvert sammenhængende farvefelt. Åbn **Brugte farver** for at se de tilsvarende numre. I **Kontur** viser paletten nu farverne bag konturerne. Tallene kommer også med i den gemte PNG. På meget små felter kan tallene overlappe.

## Skift en farve

Klik på **Tilfældige farver** for at give hele paletten nye farver. Felternes form bevares, og felter med samme farve får samme nye farve. Klik igen for at prøve en ny palet. I BW hedder knappen **Tilfældige gråtoner**. Slå **Kontur** fra for at bruge knappen.

Slå **BW (gråtoner)** til for at vise både automatiske og manuelt valgte farver i gråtoner. Klik på et farvefelt for at justere gråtonen fra sort (0) til hvid (255), og tryk **OK**. PNG og JSON bruger den viste palet.

Slå BW fra for at vende tilbage til farverne. Dine gråtonevalg huskes for den aktuelle palet. Ændrer du en farve i farvetilstand, får det pågældende område en ny gråtone beregnet ud fra farven.

Klik på selve farvefeltet under **Brugte farver**, vælg en ny farve i Windows’ farvevælger, og tryk **OK**. Alle områder med den valgte farve skifter sammen. Ændringen gælder både forhåndsvisning, PNG og JSON. Hvis to farver bliver ens, vises de som én farve i listen.

Du kan stadig justere **Kantforenkling** og **Kantpræcision** med dine egne farver. Appen vælger automatisk en ny palet, når du ændrer **Antal niveauer**, klikker på **Nulstil indstillinger** eller åbner et nyt billede.

## Eksportér farver som JSON

Klik på **Eksportér farver som JSON…** under farvelisten, og vælg, hvor filen skal gemmes. Appen foreslår billedets navn med `-farver.json` tilføjet. Filen indeholder alle farver i samme rækkefølge som i listen. Feltet `exactMatch` angiver, om CSS-navnet svarer præcist til farven.

```json
[
  {"hex":"#FF0000","rgb":{"r":255,"g":0,"b":0},"cssName":"Red","exactMatch":true},
  {"hex":"#0000FE","rgb":{"r":0,"g":0,"b":254},"cssName":"Blue","exactMatch":false}
]
```

## Store billeder og fejl

Cutout kontrollerer billedets mål, før det indlæses i fuld opløsning. Grænsen er 64 millioner pixels i alt og 32.767 pixels på hver led. Et billede på 8.000 × 8.000 pixels ligger lige på grænsen. Selv en lille JPEG-fil kan kræve meget hukommelse, når den åbnes.

Hvis billedet er for stort, eller der mangler hukommelse, kan du åbne en kopi med lavere opløsning. Cutout formindsker ikke originalen automatisk.

Ved eksport af PNG og JSON skriver appen først til en midlertidig fil i den valgte mappe. Den erstatter først en eksisterende fil, når skrivningen er gennemført.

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
