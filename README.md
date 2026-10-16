# BA Traduction

Play **Blue Archive** on PC **in your language**, on both the **JP** client (Yostar) and the **Global** version (Steam).

Game text is translated on the fly by an AI that runs **on your PC** (through Ollama): no account, no key, nothing is sent over the internet. Each line is translated only once; after that it appears instantly. You can also plug in an online AI (Claude, ChatGPT, Gemini, DeepL…) with an API key.

The app and the browser extension follow your Windows / browser language (French or English).

---

## Step-by-step installation

> About 15 minutes, plus the AI model download (≈ 9 GB).

### Step 1 — Install Ollama (the AI engine)

1. Go to **https://ollama.com/download** and click **Download for Windows**.
2. Open the downloaded file (`OllamaSetup.exe`) and click **Install**.
3. That's it: Ollama starts in the background (small llama icon next to the clock).

### Step 2 — Download BA Traduction

1. At the top of this GitHub page, in the file list, click **`BATraduction.exe`**.
2. On the page that opens, click **Download raw file** (down arrow, on the right).
3. Put the file in a folder of your own, e.g. `Documents\BA Traduction`. Its data (cache, settings, corrections) is created next to it in a `Data` subfolder: everything stays in one place, and copying the folder is enough to back up or move BA Traduction. Avoid `Program Files`, where the app cannot write.

> Nothing else to install: everything is included in the file.

### Step 3 — First launch

1. Double-click **`BATraduction.exe`**.
2. If Windows shows **"Windows protected your PC"**: click **More info**, then **Run anyway** (this appears for any unsigned program).
3. At the top of the window, click **Download the model**. Wait until the message turns green: **"Active — ready to translate"**. This can take a few minutes to an hour depending on your connection.

### Step 4 — Enable the translation in the game

1. **Close the game** if it is open.
2. In BA Traduction, on the card of your version (**JP** or **Global**), click **Install**. It should show **Translation enabled** in green.
   If the game is not found, click **Change folder…** and pick the folder that contains `BlueArchive.exe`.

### Step 5 — Play

1. Start BA Traduction (if it is not already running).
2. Start the game **as usual** (Yostar launcher for JP, Steam for Global).
3. **Keep BA Traduction open** while you play. You can minimize it: it goes next to the clock.

A line never seen before stays in the original language for a second or two, then switches. The very first translation of a session can take up to 40 seconds (the AI is loading).

---

## Choosing another language

Default language: French or English, depending on Windows. To translate into another language: **Language and engine…** → **Translate into**, then **Save** and restart the game.

Available languages: Français, English, Español, Deutsch, Italiano, Português (Brasil), Polski, Русский, Türkçe, Bahasa Indonesia, Tiếng Việt, 한국어, 简体中文, 繁體中文.

> Languages with non-Latin scripts or many accents (Russian, Korean, Chinese, Vietnamese) may display poorly if the game font lacks their characters.

Each language has its own cache: switching languages and back loses nothing.

---

## Using an online AI (optional)

By default, translation is **local and free** with Ollama. You can instead use the AI of your choice with an **API key**: translations are usually better, and you need neither Ollama nor a big graphics card, but most providers **charge** for usage.

1. In BA Traduction, click **Language and engine…**
2. Pick the engine:
   - **Claude (Anthropic)**: create a key at **https://console.anthropic.com** (*API Keys*) and paste it in **API key**. Choose the model in the list.
   - **Other AI**: pick the **provider** in the list, paste your **key** and enter the **exact model name** as the provider lists it. The address is prefilled.

     | Provider | Where to create the key |
     |---|---|
     | OpenAI (ChatGPT) | platform.openai.com |
     | Google Gemini | aistudio.google.com |
     | Mistral | console.mistral.ai |
     | DeepSeek | platform.deepseek.com |
     | xAI (Grok) | console.x.ai |
     | Groq | console.groq.com |
     | OpenRouter (hundreds of models from every provider) | openrouter.ai |
     | Together AI | api.together.ai |
     | Qwen (Alibaba Cloud) | alibabacloud.com |
     | Moonshot (Kimi) | platform.moonshot.ai |
     | LM Studio (local AI) | no key |
     | **Other (custom address)** | any service compatible with the OpenAI format: enter its API address |

   - **DeepL**: a dedicated translator with a free plan. Create a "DeepL API" key at **deepl.com**. The glossary does not apply to DeepL, but your corrections do.
3. Click **Test**: a sample sentence should appear in the chosen language.
4. Click **Save**. Tick **"Retranslate lines already cached for this language"** if you want everything redone with the new engine.
5. Restart the game.

Each provider keeps its own key and model: you can switch between them without retyping everything. Keys are stored **encrypted** on your PC (tied to your Windows session) and are only sent to the chosen provider. To go back to the free mode: **Language and engine… → Local (Ollama)**.

---

## Browser extension: translating Japanese websites

The **`extension`** folder contains **BA Traduction Web**, an extension for **Chrome, Edge, Brave or Opera** that translates Japanese web pages with the same engine and language as the app.

**Install (once):**
1. Download the repository (green **Code** button → **Download ZIP**) and unzip it, or copy the `extension` folder somewhere permanent.
2. Open **`chrome://extensions`** (or **`edge://extensions`**).
3. Turn on **Developer mode** (top right).
4. Click **Load unpacked** and select the **`extension`** folder itself (the one that contains `manifest.json`).
5. Pin the blue **BA** icon (puzzle piece 🧩 → pin).

**Use:**
- **BA Traduction must be open**: it does the translating.
- **eplus.jp is translated automatically.** On any other site: click the **BA** icon → **Translate this page**, or press **Alt+T**.
- **Alt+T** again (or a click on the blue bubble) shows the original. Hover a translated text to see the original.
- To translate a site automatically: open it, click **BA** and tick **Translate automatically on …**.

---

## Everyday use

| I want to… | I do… |
|---|---|
| Play translated | Open BA Traduction, then start the game |
| Play in the original language | Game closed: **Disable** button |
| Turn the translation back on | Game closed: **Enable** button |
| Remove everything | Game closed: **Uninstall** button |
| Fix a translation | In the **Log**, right-click the line → **Correct…**, **Retranslate** or **Forget** (applied in game within seconds) |

---

## Graphics card

The **Graphics card** panel shows live (NVIDIA cards):

- GPU **usage**, with a chart of the last minute;
- **video memory (VRAM)** used and total;
- **temperature**;
- the **loaded AI model** and how much VRAM it takes;
- a **local AI diagnostic**, with a colored dot:

| Dot | Meaning |
|---|---|
| 🟢 Ideal for local AI | Plenty of video memory: fast, free local translation |
| 🔵 Suitable / online AI active | It works, or an online AI is in use (the app says whether local would work) |
| 🟠 Tight / memory busy / too hot | May slow down: close other apps, use a lighter model or switch to an online AI |
| 🔴 Not powerful enough | Not enough video memory: use an online AI (free DeepL, Gemini, Claude…) |

The local model takes about **9 GB of VRAM** while loaded. During a game session it stays loaded to avoid any wait; when the game closes, VRAM is freed automatically. Outside the game, it is freed after a few minutes without translations. To get the memory back right away (e.g. before another game), click **Free VRAM**, also available by right-clicking the icon next to the clock. The model reloads automatically on the next translation.

If Ollama is closed, BA Traduction starts it on launch, or via the **Start Ollama** button.

---

## Reliability and quality

- **What you read comes first**: the most recent text is translated first, and texts no longer on screen are skipped, so a screen full of labels no longer blocks dialogue.
- **Nothing is lost**: if a translation fails (AI busy, Ollama starting…), it is retried automatically up to 4 times.
- **No sentence fragments**: text that types out letter by letter is translated only once it is complete. If fragments still appear, raise the **Delay** in **Language and engine…** (e.g. 1,200 ms).
- **Context**: the latest lines are passed to the AI to keep the tone and meaning of a conversation.
- **Quality check**: an empty, too long, too short, still-Japanese or note-laden translation is redone automatically; if it is still bad, it is not saved.
- **Two-click fixes**: right-click a line in the **Log**:
  - **Retranslate**: redoes the translation now;
  - **Correct…**: you write the right translation yourself (saved to your corrections);
  - **Forget**: the translation is redone the next time it is shown.

  The game receives the change within seconds, without restarting.

---

## Troubleshooting

| Problem | Solution |
|---|---|
| Red dot "Ollama…" | Ollama is closed or missing: **Start Ollama** button (or **Install Ollama** if it is not installed yet). |
| Texts stay in Japanese / English | Check that BA Traduction is **open** and shows **Active** in green, and that the game card says **enabled**. |
| The game no longer starts | Game closed: click **Disable**. The game is back to its original state. |
| "Another XInput1_3.dll is present" | Another translation tool is installed in the game. **Install** sets it aside and replaces it. Do not use both at the same time. |
| "Port 5050 is already used" | BA Traduction is already open (look next to the clock). |
| Very slow translation | The local AI needs a recent graphics card (12 GB of video memory recommended). |

---

## Customizing translations

**Data folder** button in the app (the `Data` subfolder next to `BATraduction.exe`):

| File | Purpose |
|---|---|
| `corrections.tsv` | Your French corrections, applied before anything else. One per line: `original text` + **Tab** + `your translation`. Other languages: `corrections.<code>.tsv` (e.g. `corrections.es.tsv`). |
| `glossary.md` | Terms imposed on the AI for French (Sensei, students, Kivotos, menu names…). |
| `cache.jsonl` | Every translation done so far. Deleting it makes everything translate again. |
| `engine.json` | Engine, language and encrypted keys. |
| `paths.ini` | Game folders you picked. |

After editing: close and restart BA Traduction, then the game.

---

## Requirements

- Windows 10 or 11, 64-bit
- Local mode: a graphics card with 12 GB of video memory or more (recommended) and ≈ 10 GB of disk space
- API key mode (Claude or other): an internet connection is enough

---

## For developers

### How it works

```
Game ──► XInput1_3.dll ──► BA Traduction (127.0.0.1:5050) ──► Ollama (qwen2.5:14b)
                                                          ├─► Claude API (Anthropic SDK)
                                                          ├─► OpenAI-compatible API (Gemini, Mistral, DeepSeek…)
                                                          └─► DeepL API
Browser extension ──────────┘
```

- `XInput1_3.dll` is loaded by the game, hooks `UILabel.set_text`, swaps known texts and sends the others to the translator; gamepad calls are forwarded to Windows' XInput. GC handles are pointer-sized, which supports both Unity 2021 (Global) and Unity 6 (JP).
- `BATraduction.exe` manages the per-game install and serves translations (cache, glossary, corrections, quality check, context).
- The extension sends page texts to the same local server (`domain=web` mode, with a ticketing vocabulary and its own cache).

Server endpoints (local only): `GET /translate?from=ja|en&text=…[&domain=web]`, `GET /cache?from=…`, `GET /changes?from=…&since=…`.

### Advanced settings

`BAtrad.ini` in the game folder:

| Key | Default | |
|---|---|---|
| `from` | `ja` (JP) / `en` (Global) | Source language |
| `port` | `5050` | Translator port |
| `debounce_ms` | `800` | Delay before translating changing text |
| `assembly` / `class` / `setter` | `BlueArchive.dll` / `UILabel` / `set_text` | Hooked display function |

DLL log: `BAtrad.log` in the game folder.

### Building

Requirements: Visual Studio 2022 (C++ workload) and the .NET 8 SDK or newer.

```bat
dll\build.bat
dotnet publish app\BATraduction.csproj -c Release -o app\publish
```

Result: `app\publish\BATraduction.exe`, self-contained (.NET runtime and DLL included).

### Layout

```
BATraduction.exe  Ready-to-use app
app/              BA Traduction app (C# / WinForms)
dll/              XInput1_3.dll (C++) and MinHook (BSD license, see dll/minhook/LICENSE.txt)
extension/        BA Traduction Web browser extension (Manifest V3)
glossary.md       Default French glossary
```

---

## Disclaimer

Unofficial personal project, not affiliated with Nexon, Yostar or NEXON Games. Modifying the game client may break its terms of service and carries a risk of account sanctions. Use at your own risk.
