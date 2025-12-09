# pantalla

## Overview
pantalla is a WPF control center that lets an operator search biblical content, curate supporting media, and drive two independent projection outputs (salón for the congregation and púlpito for the podium). The application boots into `MainWindow`, which wires together several custom user controls defined under `Views/` and orchestrates their events inside `MainWindow.xaml.cs`.

## Layout
- **SearchSection** (`Views/SearchSection.*`) offers type-ahead lookup over the Bible chapters loaded from `peshitta.csv` by `BibleDataService`. Submitting a match raises `ChapterSelected`, which `MainWindow` handles by pushing the verses into `SourcesSection`.
- **SourcesSection** (`Views/SourcesSection.*`) is the operator’s workspace. Observable lists track Bible verses, background images, lyrics, and a heterogeneous execution sequence. It exposes snapshot helpers plus preview/project events for every resource type. It also persists the current state to `%AppData%\pantalla\sourcesState.xml` through `SourcesPersistenceService` so the UI rehydrates between sessions.
- **ProjectionSection (salón & púlpito)** provides real-time previews, navigation buttons, and project toggles. The salón panel is always active; the púlpito panel mirrors the salón unless `_isPulpitoIndependent` is enabled. Both panels call back into `MainWindow` for Prev/Next/Project.
- **CustomText** and **TimerResource** controls let the operator craft ad-hoc messages or countdown timers. Each control manages its own placeholders, color/image pickers, and raises projection/sequence events with `CustomTextPayload` or `TimerPayload`.

## Data & Services
- `Models/DataModels.cs` defines domain types (Bible verses, images, lyrics, sequence entries, custom text, timers). Each payload carries both text and styling metadata, so projection windows can paint consistent backgrounds and fonts.
- `BibleDataService` parses `peshitta.csv`, normalizes book names, and exposes `Chapters` plus helper lookups. Encoding fallbacks ensure corrupted characters do not break the import.
- `SourcesPersistenceService` serializes/deserializes the operator’s curated sources and sequence using XML DTOs.
- `ProjectionStyleSettingsService` stores global projection styles (header/content colors, background images).
- `ImageCache` memoizes `BitmapImage` instances keyed by path, last-write ticks, and decode dimensions to avoid repeatedly decoding large background files.

## Projection Workflow
1. **Previewing**: When the operator selects a verse, image, lyric, custom text, timer, or sequence entry, `MainWindow` updates the salón preview panel first (`SalonProjectionControl`). If the púlpito is linked, it mirrors the same preview; if independent, it keeps its own state.
2. **Projecting**: Pressing “Proyectar” (or toggling the checkboxes in the control area) ensures a `ProjectionWindow` exists for each output, positions it on the monitor reported by `Forms.Screen`, and feeds the selected payload. Helper methods (`ApplyChapterStyleToWindow`, `ApplyLyricStyleToWindow`, `ApplyCustomTextToWindow`) translate model metadata into brushes, fonts, and background images.
3. **Navigation**: Prev/Next buttons call `NavigateRelative`, which figures out the active list (chapter verses, resources, lyrics, or the programmed sequence) and steps the preview cursor accordingly. Live projection continues showing the previously “taken” item until the operator explicitly sends the preview live.
4. **Timers**: Timers use a `DispatcherTimer` that ticks once per second. When armed, the preview shows the formatted remaining time; when taken live, the projection window switches to large typography and updates both salon and púlpito displays if linked.

## Build & Run
Use the Visual Studio Developer Command Prompt (the repo includes `promts` with the reminder):

```cmd
msbuild pantalla.csproj /t:Build /p:Configuration=Release /p:Platform=AnyCPU
```

Launch the resulting executable from `bin/Release`. Connect secondary displays (or virtual monitors) before starting so the salón and púlpito windows can bind to the intended screens.

## Transmission Setup

### OBS prerequisites
1. Install OBS Studio 32.0.2 (64-bit) and enable the official WebSocket server (Tools > WebSocket Server Settings). Keep the endpoint reachable on the same LAN as pantalla.
2. Download the OBS Multi RTMP plugin (`obs-multi-rtmp-0.7.3.0-windows-x64.zip`) from <https://github.com/sorayuki/obs-multi-rtmp/releases/>.
3. Copy `obs-multi-rtmp.dll` and `obs-multi-rtmp.pdb` into `C:\Program Files\obs-studio\obs-plugins\64bit\`, then copy the accompanying data folder into `C:\Program Files\obs-studio\data\obs-plugins\obs-multi-rtmp\`.

> Use the OBS WebSocket server as pantalla control endpoint; the RTMP plugin only handles video output multiplexing while WebSocket exposes scene/control automation.

### Configuring pantalla
- Right-click the SALON preview and choose **Configurar Transmision** to open the transmitter configuration window.
- Provide the OBS WebSocket host, port, and password (defaults: `172.18.126.11`, `4455`, `pG8F185RIq027HTf`).
- Add RTMP destinations (nginx, YouTube, etc.) through the plugin and store matching presets in pantalla so the operator can arm them quickly.
- Use the built-in **Test Connection** button to confirm the WebSocket handshake before leaving the dialog.

### Runtime indicators
- `TransmisionStatusIndicator` mirrors the Salon monitor indicator but reports whether the WebSocket transmitter is connected (`Transmisor conectado/desconectado` tooltip).
- Existing monitor indicators now show `Monitor conectado/desconectado` tooltips so operators can distinguish transport errors from display issues.

### Typical workflow
1. Launch OBS, confirm the WebSocket server is listening, and load the Multi RTMP plugin with your RTMP targets (OBS handles the push to nginx or other RTMP relays).
2. Start pantalla, configure the transmitter if credentials changed, and verify both the monitor and transmitter indicators are green.
3. Operate the projection previews as usual; when you project, pantalla instructs OBS through WebSocket while OBS publishes to the configured RTMP outputs.
