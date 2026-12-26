# Hey Skydive voor Windows

Zeg **‘Hey Skydive’** om Skydive te openen en een spraakgesprek te starten. Dit onafhankelijke hulpprogramma is een bèta voor Windows x64. Het bevat geen software van OpenAI.

**Bij het starten gaat de lokale microfoonluisteraar aan.** Andere stemmen en opnamen kunnen het wakewoord activeren. Daarom vraagt de app standaard per opdracht om toestemming voordat Skydive opent. Met toestemming kan Skydive je scherm en spraak verwerken. De macro kan de aanwijzer verplaatsen en op de spraakknop klikken.

## Aan de slag

1. Controleer of de desktopversie van ChatGPT met Skydive beschikbaar is en of je daarin handmatig een spraakgesprek kunt starten. De luisteraar gebruikt Windows-spraakherkenning Engels (VS) en .NET Framework 4.8.
2. Pak de Windows-ZIP uit in een eigen, beschrijfbare map. Lees eerst [Lees mij.txt](Lees%20mij.txt). Het programma is niet digitaal ondertekend. De bronbestanden bevatten geen kant-en-klare executable.
3. Start **HeySkydive.exe** voor een losse sessie. Kies via het groene pictogram naast de klok **Stem testen (30 sec.)** om de herkenning te testen zonder Skydive te openen. Na 30 seconden werkt de gewone opdracht weer.
4. Zeg ‘Hey Skydive’. Kies binnen 30 seconden **Ja** als je wilt dat Skydive nu start met spraak en schermdelen. **Nee** is de standaardkeuze. Wacht op de spraakmodus. Mocht de knop veranderen, dan legt de handleiding uit hoe je de macro het icoon leert.

## Starten bij Windows-aanmelding

Sluit de losse versie af en voer in PowerShell vanuit de uitgepakte map `.\Install.ps1` uit. Het script installeert de app onder `%LOCALAPPDATA%\HeySkydive` en opent de app met een keuzevenster. Later vind je diezelfde keuze via rechtsklik op het golfje naast de klok → **Starten bij Windows-aanmelding**. De losse versie beheert deze instelling niet.

| Keuze | Effect bij de volgende aanmelding |
| --- | --- |
| **Ja** | Plaatst een snelkoppeling in je persoonlijke Windows-opstartmap. De lokale luisteraar start vanzelf. |
| **Nee** | Verwijdert de eigen snelkoppeling. Je start de app voortaan handmatig. |
| **Annuleren** | Behoudt de bestaande keuze. Bij een nieuwe installatie is automatisch starten standaard uit. |

De keuze geldt voor de volgende aanmelding. De huidige sessie blijft actief tot je **Afsluiten** kiest. Een blokkering in Windows Taakbeheer → Opstart-apps blijft bestaan. Een gelijknamige snelkoppeling naar een ander programma wordt ongemoeid gelaten.

**Spraak en schermdelen zonder bevestiging** is een aparte instelling, standaard uit. Schakel deze alleen bewust in. Ook bij een verkeerde herkenning kan de app dan meteen spraak en schermdelen starten. De eerste keer dat je naar deze versie overstapt, moet je deze toestemming opnieuw geven als je zonder bevestiging wilt werken.

Voer `.\Verwijder.ps1` uit de uitgepakte map uit om de installatie en de bijbehorende instellingen te verwijderen. Los gebruikte exemplaren en hun bestanden blijven in hun eigen map.

## Wat gebeurt er na herkenning?

De macro probeert de geregistreerde Skydive-sneltoets Ctrl + Shift + spatie of de startlink `codex://skydive`. Voor de sneltoets leest hij alleen de sneltoetsconfiguratie `%USERPROFILE%\.codex\skydive-tested-shortcut.json`. Als Skydive al luistert, slaat hij de klik over. Anders zoekt hij de spraakknop via Windows-toegankelijkheid of de vorm van het icoon. Na een visuele klik blijft de aanwijzer staan. De microfooncontrole kijkt naar de Windows-audiosessie van Skydive. Een actieve microfoon bewijst op zichzelf niet dat het gesprek verbonden is.

De herkenning en klik zijn gevoelig voor omgevingsgeluid, aangepaste sneltoetsen, beeldschaling en updates van de Skydive-interface. Een gesproken opdracht is in de praktijk ontvangen via de sneltoets. De alternatieve klik is in een simulatie getest.

**Bekende beperking van deze testversie.** Bij herhaalde tests met twee computerstemmen werden zes tot acht van de acht bedoelde uitspraken herkend. De test geeft een foutcode bij gemiste opdrachten. Na aanpassing werd ‘Open Skydive’ apart herkend en waren er nul foutieve activeringen bij 58 andere voorbeelden in de laatste test. Foutieve activeringen blijven mogelijk. De uitkomst kan per apparaat, omgeving en stem verschillen.

## Privacy en bediening

De luisteraar gebruikt lokale Windows-spraakherkenning. Hij maakt geen stemprofiel, bewaart geen audio of transcript en verzendt zelf geen opnamen. Een gestart Skydive-gesprek valt onder [de gegevensverwerking van Skydive](https://help.openai.com/en/articles/20001745-using-skydive-on-mac-and-windows).

De app overschrijft de volgende bestanden naast de executable. Deel deze bestanden niet bij een foutmelding.

| Bestand | Inhoud |
| --- | --- |
| `status.txt` | Laatste status, tijdstip en stand van de spraakoptie |
| `microfoon.txt` | Niveau, tijdstip, herkenningsscore en tellers |
| `laatste-start.txt` | Laatste startpoging, tijdstippen, technische stappen en eventuele knoppositie binnen de balk |
| `gevoeligheid.txt`, `automatisch-toestaan.txt` | Gevoeligheid en eventuele toestemming voor automatisch openen met spraak en schermdelen |
| `microfoon-vorm.dat` | Alleen bij handmatig aanleren een contrastpatroon van 16 × 16 punten |

Bij visuele herkenning bekijkt de macro tijdelijk een klein deel van het scherm bij de Skydive-balk. De beelden worden niet als schermafbeelding opgeslagen. Gebruik **Luisteren pauzeren** om de lokale herkenner te stoppen. Beëindig een lopende sessie afzonderlijk in Skydive.

## Zelf bouwen en testen

Gebruik PowerShell in de bronmap op Windows x64.

```powershell
.\Build.ps1
.\Test.exe --startup
.\Test.exe --icons
.\Test.exe
```

Het bouwscript gebruikt de .NET Framework-compiler van Windows. De optie `--startup` maakt en verwijdert echte snelkoppelingen in een tijdelijke testmap met een leeg doelbestand. De test wijzigt geen aanmeldinstelling. De overige tests hierboven gebruiken gesimuleerde knoppen en lokale Engelse Windows-stemmen. Ze starten geen gesprek. Met `Test.exe --mic` test je optioneel de echte microfoon. De optie `--target` controleert onder andere de aanwezigheid van het Skydive-proces. Deel geen onbewerkte diagnostische uitvoer.
