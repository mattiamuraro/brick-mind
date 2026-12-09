# BrickMind Build Engine

Microservizio Python (FastAPI) del Playground. Trasforma la forma progettata dal modello linguistico
in un modello di **mattoncini reali e montabile**:

1. **Scena → voxel** (`scene.py`, `components.py`): il progettista descrive il modello con **componenti
   collegati**: solidi (blocchi, cilindri, sfere, piramidi, tetti, anche cavi) posizionati rispetto ad altri
   (`"attach": {"to": "corpo", "side": "top"}`), più dettagli applicati a un solido: decorazioni dipinte sulla
   superficie (loghi, fasce, strisce), aperture (porte, finestre), manici e ruote. Le coordinate le calcola
   il motore: i modelli linguistici piccoli sbagliano proprio quelle. Sono ammessi anche solidi con
   coordinate assolute (`shapes`). Unità: X/Z in bottoncini, Y in mattoncini. Massimo 32 × 32 × 40.
2. **Voxel → pezzi** (`legolize.py`): ogni strato è tassellato con mattoncini reali, preferendo pezzi grandi
   e giunti sfalsati rispetto allo strato sotto (orientamento alternato). Si usano **solo combinazioni
   pezzo/colore che esistono come elementi LEGO** (snapshot Rebrickable). Con il vincolo "solo i miei pezzi"
   la tassellazione consuma le scorte dell'utente e, se un colore finisce, usa i pezzi posseduti del colore
   più simile.
   Sui solidi inclinati (tetti, piramidi, sfere, o qualunque solido con `"slopes": true`) i gradini diventano
   **tegole 45°**, **angoli convessi** e **colmi**: una tegola si posa solo dove la cella con gli stud regge
   lo strato sopra, così le testate verticali dei tetti restano verticali.
3. **Verifica degli incastri**: due pezzi sono collegati solo se uno poggia sull'altro con almeno un
   bottoncino in comune (le parti inclinate di tegole e colmi non hanno stud). Prima si cercano le parti che nessuna disposizione può collegare (sospese, o
   appoggiate solo di lato a pezzi di altro colore); poi, se dopo la tassellazione qualche pezzo è staccato,
   si ritenta con variazioni casuali concentrate attorno ai pezzi staccati. Il modello è valido solo se tutti
   i pezzi formano un'unica struttura sulla piastra base.
4. **Passi** (`instructions.py`): strato per strato dal basso; ogni passo aggiunge solo pezzi che si
   incastrano a quelli già montati. I pezzi che pendono sotto altri vengono agganciati in un passo dedicato.
5. **Uscite**: distinta, posizioni, passi, file **LDraw** (`ldraw.py`) e immagini isometriche **SVG**
   (`render.py`) del modello o di un passo.

## Modalità

- `strict` (default): se la scena non è costruibile restituisce `status: "invalid"` e i problemi, in inglese,
  da girare al progettista perché corregga la scena.
- `repair`: corregge da solo eliminando ciò che non regge (e lo segnala negli avvisi).

L'API .NET chiede fino a `Playground:MaxDesignAttempts` correzioni al progettista, poi usa `repair`.

Durante la conversazione e con la bozza il progettista allega uno **schizzo 3D** (la stessa scena, più
semplice): `/v1/preview` lo costruisce e lo disegna come anteprima del risultato, e il progetto completo
parte da quello schizzo.

## API

| Metodo | Percorso      | Descrizione                                   |
|--------|---------------|-----------------------------------------------|
| GET    | `/health`     | Stato del servizio                            |
| GET    | `/v1/catalog` | Colori utilizzabili e pezzi della libreria    |
| POST   | `/v1/builds`  | Scena (+ inventario facoltativo) → modello    |
| POST   | `/v1/render`  | Posizioni dei pezzi (+ passo) → SVG           |
| POST   | `/v1/preview` | Scena (anche uno schizzo) → SVG in modalità `repair`; 422 se nulla è costruibile |

JSON in camelCase. Documentazione interattiva su `/docs` quando il servizio è in esecuzione.

## Banco di prova del progettista

`BrickMind.ApiService.Tests/Benchmarks` contiene una dozzina di richieste tipiche (`designer-cases.json`) e un
test esplicito che le passa al progettista e al motore veri, come fa il Playground, e scrive un report HTML con
schizzo e modello finale di ogni richiesta. Serve a confrontare modelli e prompt su casi concreti:

```bash
# Ollama con il modello scaricato e questo servizio in esecuzione (porta a scelta)
.venv/Scripts/python -m uvicorn brickengine.main:app --port 8765
BRICKMIND_ENGINE_URL=http://localhost:8765 BRICKMIND_DESIGNER_MODEL=qwen3:4b-instruct   dotnet test ../BrickMind.ApiService.Tests --filter TestCategory=Benchmark --logger "console;verbosity=detailed"
```

## Sviluppo

L'AppHost Aspire avvia il servizio (`AddUvicornApp(...).WithPip()`), crea `.venv` e installa le dipendenze.
Serve Python 3.12 o successivo. Per lavorare sul servizio da solo:

```bash
python -m venv .venv
.venv/Scripts/python -m pip install -e ".[test]"   # su Linux/macOS: .venv/bin/python
.venv/Scripts/python -m pytest
.venv/Scripts/python -m uvicorn brickengine.main:app --reload
```

## Catalogo dei pezzi

| Famiglia | Codici |
|----------|--------|
| Mattoncini | 3005, 3004, 3622, 3010, 3009, 3008, 6111, 6112, 2465, 3003, 3002, 3001, 2456, 3007, 3006, 2356, 6212 |
| Piastre | da 1 x 1 a 16 x 16 (3024 … 91405), compresa 2 x 16 (4282) |
| Tegole 45° | 3040b (2 x 1), 3039 (2 x 2), 3038 (2 x 3), 3037 (2 x 4) |
| Angolo convesso 45° | 3045 |
| Colmi 45° | 3044c / 3044b (2 x 1), 3043 (2 x 2) |
| Basi | 3867 (16 x 16), 3857 (16 x 32), 3811 (32 x 32) |

`brickengine/data/catalog.json` contiene, per ogni pezzo della libreria, i colori in cui esiste davvero
come elemento LEGO. Orientamento e origine di ogni pezzo nel file LDraw sono verificati dai test
(`tests/test_ldraw.py`) sugli ingombri dei file ufficiali della libreria LDraw. Si rigenera con:

```bash
.venv/Scripts/python scripts/update_catalog.py
```

Dati: [Rebrickable](https://rebrickable.com/downloads/), di cui è richiesta l'attribuzione.
LEGO® è un marchio del Gruppo LEGO, che non sponsorizza né approva questo progetto.
