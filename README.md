<div align="center">

# N-Back Focus

**Plataforma multiplataforma de entrenamiento cognitivo Dual / Multi N-Back con rigor psicométrico, arquitectura limpia y cero dependencias externas en el dominio.**

![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![.NET MAUI](https://img.shields.io/badge/.NET%20MAUI-XAML%20SourceGen-0284C7?style=for-the-badge)
![SQLite](https://img.shields.io/badge/SQLite-Local--First%20WAL-003B57?style=for-the-badge&logo=sqlite&logoColor=white)
![Tests](https://img.shields.io/badge/xUnit-50%20Tests%20Passing-10B981?style=for-the-badge)
![Build](https://img.shields.io/badge/Warnings-0-10B981?style=for-the-badge)
![CI/CD](https://img.shields.io/badge/CI%2FCD-GitHub%20Actions-2088FF?style=for-the-badge&logo=githubactions&logoColor=white)
![Platforms](https://img.shields.io/badge/Platforms-Windows%20%7C%20Android%20%7C%20iOS%20%7C%20macOS-1E293B?style=for-the-badge)

</div>

---

## Resumen Ejecutivo

**N-Back Focus** es una aplicación nativa construida en **.NET 10 MAUI** diseñada bajo **Clean Architecture** en **6 proyectos desacoplados**. Más allá de una implementación convencional del clásico ejercicio de memoria de trabajo, el proyecto aplica modelos psicométricos formales (Teoría de Detección de Señales), síntesis de audio PCM de baja latencia, renderizado vectorial a 60+ FPS, persistencia transaccional *local-first* con migraciones versionadas y pipelines completos de CI/CD con empaquetado **MSIX** y **Android APK/AAB**.

### Lo que destaca a nivel de ingeniería
- **Dominio 100% puro y testeable (`NBack.Core`)**: Cero dependencias de UI o base de datos; máquina de estados determinista dirigida por `Tick(TimeSpan)` sin `Task.Delay` ni deriva temporal al pausar.
- **Presentación desacoplada (`NBack.Presentation`)**: ViewModels reales (`CommunityToolkit.Mvvm` con propiedades `partial` compatibles con NativeAOT/WinRT) probados unitariamente sobre `net10.0` en Windows y Linux mediante abstracciones de navegación, reloj y plataforma.
- **Gráficos vectoriales nativos sin librerías pesadas**: Tablero 3×3 / 4×4, anillo circular de meta diaria, curva dual interactiva ($N$ + $d'$) y mapa de calor de 90 días con tooltips táctiles y hover renderizados con `Microsoft.Maui.Graphics` (`IDrawable`).
- **Audio DSP en C# puro**: Sintetizador WAV 16-bit PCM (44.1 kHz, envolvente ADSR) + normalizador de sonoridad RMS (`-16 dBFS`) con limitador de pico y precarga en RAM (<15 ms de latencia, offline).
- **Calidad verificada**: **50 pruebas automatizadas** (unitarias + integración SQLite `:memory:` + validación binaria RIFF/WAVE + ViewModels + paridad bilingüe `.resx`) y compilación con **0 advertencias y 0 errores**.

---

## Características Principales

### Motor Cognitivo y Ciencia del Entrenamiento
- **5 modalidades extensibles** mediante `[Flags] enum StimulusModality`:
  - **Single** (Posición o Audio)
  - **Dual N-Back** (Posición + Audio — estándar Jaeggi et al., 2008)
  - **Triple N-Back** (+ Color en paleta accesible Okabe-Ito)
  - **Quad N-Back** (+ 8 formas geométricas vectoriales)
  - **Dual + Aritmética Mental (`∑`)**: genera deliberadamente expresiones equivalentes distintas en coincidencias (p. ej. `2 + 4` frente a `9 − 3`) para entrenar cálculo real y no reconocimiento visual de texto.
- **Generación estadística controlada (`SequenceGenerator`)**: garantiza ~30% de objetivos por canal, coincidencias simultáneas en modos multi-modal, cero coincidencias accidentales en no-objetivos, soporte de semillas deterministas (`Seed`) e inyección opcional de **trampas (*lures* $N-1 / N+1$)**.
- **Psicometría avanzada (`ScoringEngine`)**:
  - Precisión Jaeggi: $\text{TP} / (\text{TP} + \text{FN} + \text{FP})$ (evita inflación por inactividad).
  - Sensibilidad **$d'$** (Teoría de Detección de Señales) con corrección log-lineal de Hautus (1995) y función probit inversa de Acklam (error $< 1.15 \times 10^{-9}$).
  - Sesgo de respuesta **$c$**, tiempos de reacción (media, mediana, P90) y **Tasa de Resistencia a Lures**.
- **Dificultad adaptativa dual**: ajuste automático de **$N$** y modo **Auto-Velocidad (ISI adaptativo)** que acelera o relaja la cadencia según tu dominio.
- **Sesión Diaria Guiada**: encadena bloques automáticamente con descansos de 15 s (pausables) y resumen global consolidado.

### Experiencia de Usuario, Audio y Accesibilidad
- **Diseño *Obsidian Focus*** (tema oscuro por defecto + claro/sistema), tipografía tabular monoespaciada sin saltos horizontales y micro-animaciones de pulsación.
- **Flujo 100% por teclado en escritorio** (Windows `PreviewKeyDown` + macOS `UIKeyCommand`): `Enter` inicia/continúa, `A/S/K/L/M` responden canales (personalizables), `Espacio` pausa y `Esc` sale; en móvil, botones ergonómicos con respuesta háptica.
- **Modo Visual / Silencioso accesible**: proyecta el símbolo auditivo en el centro del tablero sin mover la mirada, permitiendo entrenar sin auriculares o con discapacidad auditiva.
- **Internacionalización en caliente (`es` / `en`)**: archivos `.resx` respaldados por `LocalizedStrings` (`INotifyPropertyChanged`) que actualizan toda la interfaz sin reiniciar.

### Datos, Analítica y Portabilidad
- **Local-first con SQLite (`WAL`)**: 6 tablas relacionales, migraciones versionadas (`PRAGMA user_version` v1 → v2), múltiples perfiles locales, rachas en zona horaria local, 14 logros e historial clicable con inspección ensayo por ensayo.
- **Exportación científica y respaldo portable**: exportación **CSV** (sesiones y ensayos para Excel/Python/R), respaldo e importación **JSON** idempotente (sin duplicados) con `FilePicker` y `Share.Default`.

---

## Arquitectura y Decisiones Técnicas

### Dependencias entre Proyectos

```mermaid
flowchart TD
    APP["NBack.App (.NET 10 MAUI: Views, Drawables, Audio MAUI, Platforms)"]
    PRES["NBack.Presentation (net10.0: ViewModels + Abstracciones)"]
    AUDIO["NBack.Audio (net10.0: Sintetizador PCM WAV + RMS)"]
    DATA["NBack.Data (net10.0: Microsoft.Data.Sqlite + Export CSV/JSON)"]
    CORE["NBack.Core (net10.0: Motor Cognitivo, SDT d', i18n .resx)"]
    TESTS["NBack.Tests (net10.0: xUnit — 49 Pruebas)"]

    APP --> PRES
    APP --> AUDIO
    APP --> DATA
    APP --> CORE
    PRES --> CORE
    PRES --> AUDIO
    PRES --> DATA
    AUDIO --> CORE
    DATA --> CORE
    TESTS --> CORE
    TESTS --> AUDIO
    TESTS --> DATA
    TESTS --> PRES
```

### Máquina de Estados de Sesión (`SessionController`)

```mermaid
stateDiagram-v2
    [*] --> Idle
    Idle --> Countdown : Start()
    Countdown --> StimulusOn : "3..2..1 completado"
    StimulusOn --> InterStimulusWait : "StimulusDurationMs"
    InterStimulusWait --> StimulusOn : "Siguiente ensayo"
    InterStimulusWait --> Completed : "Último ensayo evaluado"
    StimulusOn --> Paused : Pause()
    InterStimulusWait --> Paused : Pause()
    Paused --> StimulusOn : Resume()
    Paused --> InterStimulusWait : Resume()
    Paused --> Aborted : Abort()
    Completed --> [*]
    Aborted --> [*]
```

### Trade-offs Arquitectónicos Clave

| Decisión | Alternativa descartada | Razón técnica |
| :--- | :--- | :--- |
| **`Microsoft.Data.Sqlite` + SQL parametrizado + `PRAGMA user_version`** | Entity Framework Core | Arranque en frío <20 ms en móvil, compatibilidad limpia con *trimming*/AOT y control SQL exacto para agregaciones analíticas. |
| **Controles vectoriales con `GraphicsView` (`IDrawable`)** | Librerías de gráficas de terceros | Cero riesgo de ruptura con .NET 10, control pixel-perfect de tooltips/animaciones y menor tamaño de binario. |
| **Máquina de estados `Tick(TimeSpan)`** | Temporizadores `Task.Delay` acoplados a UI | Cero deriva temporal en pausa/reanudación y pruebas deterministas de partidas completas en milisegundos. |
| **Librería `NBack.Presentation` (`net10.0`)** | ViewModels dentro del ejecutable MAUI | Permite ejecutar pruebas unitarias de los ViewModels reales en Linux CI (`ubuntu-latest`) sin emuladores. |
| **XAML `SourceGen` + propiedades `partial` (`MVVM Toolkit 8.4`)** | Reflexión en runtime / campos backing antiguos | Validación de bindings en compilación, compatibilidad CsWinRT/AOT y **0 advertencias** del compilador. |

---

## Estructura del Repositorio

```text
N-BackApp/
├── .github/workflows/
│   ├── ci.yml                      # CI: pruebas + cobertura (Ubuntu) y build Release (Windows)
│   └── release-package.yml         # CD: empaquetado Windows MSIX + Android APK & AAB
├── src/
│   ├── NBack.Core/                 # Dominio puro: Engine, Session, Analytics, Models, Localization (.resx)
│   ├── NBack.Audio/                # Síntesis PCM WAV, envolvente ADSR y normalización RMS
│   ├── NBack.Data/                 # SQLite WAL, migraciones v1→v2, repositorios y CSV/JSON
│   ├── NBack.Presentation/         # ViewModels y servicios desacoplados con abstracciones de plataforma
│   └── NBack.App/                  # App .NET 10 MAUI (Views, Controls, Converters, Resources, Platforms)
├── tests/
│   └── NBack.Tests/                # 8 suites xUnit (50 pruebas automatizadas)
├── tools/
│   ├── GenerateVoiceClips.ps1      # Generador offline de clips WAV normalizados (ES/EN/Números)
│   └── PackageRelease.ps1          # Empaquetado local Windows MSIX y Android APK/AAB
├── Directory.Build.props           # Configuración global de compilación (Nullable, Deterministic, etc.)
└── NBackApp.slnx                   # Solución .NET 10
```

---

## Estrategia de Pruebas y Calidad

La suite en `tests/NBack.Tests` ejecuta **50 pruebas en ~0.6 s** cubriendo toda la pirámide lógica:

| Suite | Alcance verificado |
| :--- | :--- |
| `SequenceGeneratorTests` | Proporción exacta de objetivos (~30%), determinismo por semilla, coincidencias simultáneas, inyección de lures y cuadrícula 4×4. |
| `ScoringAndAdaptiveTests` | Probit inversa de Acklam, precisión Jaeggi vs. estándar, $d'$ Hautus, tiempos de reacción, resistencia a lures y umbrales adaptativos. |
| `SessionControllerTests` | Ciclo de vida completo con reloj falso, bloqueo de doble pulsación y pausa/reanudación sin deriva. |
| `StreakAndAchievementTests` | Cálculo de rachas en zona horaria, mapa de calor de 90 días y desbloqueo idempotente de logros. |
| `SqliteRepositoryAndExportTests` | Integración real sobre SQLite `:memory:`, transacciones, agregación SQL de lures, CSV y round-trip JSON idempotente. |
| `PcmWavGeneratorTests` | Validez binaria de cabeceras RIFF/WAVE, ausencia de clipping y ganancia de `NormalizeWavLoudness`. |
| `CognitiveEvolutionTests` | Auto-Velocidad (ISI), expresiones aritméticas equivalentes distintas, migración SQLite v2 y `GuidedWorkoutState`. |
| `ViewModelsAndLocalizationTests` | Flujos reales de `HomeViewModel`, `GameViewModel`, `SettingsViewModel` y `LocalizedStrings` (`es`/`en`) con dobles de prueba. |

---

## Inicio Rápido

### Prerrequisitos
- [.NET 10 SDK](https://dotnet.microsoft.com/) (`10.0.x`)
- Workload de MAUI para Windows: `dotnet workload install maui-windows` *(y `android` si deseas compilar APK/AAB)*

### Compilar, Probar y Ejecutar
```powershell
# 1. Compilar los 6 proyectos de la solución
dotnet build NBackApp.slnx

# 2. Ejecutar las 50 pruebas automatizadas
dotnet test tests/NBack.Tests/NBack.Tests.csproj

# 3. Ejecutar la aplicación nativa en Windows
dotnet run --project src/NBack.App/NBack.App.csproj -f net10.0-windows10.0.19041.0
```

### Atajos de Teclado por Defecto (Escritorio)

| Tecla | Acción |
| :---: | :--- |
| `Enter` | Iniciar entrenamiento (Inicio) / Siguiente bloque (Resumen) |
| `A` / `L` | Coincidencia de **Posición** / **Audio** |
| `S` / `K` / `M` | Coincidencia de **Color** / **Forma** / **Aritmética** |
| `Espacio` | Pausar / Reanudar partida |
| `Esc` | Salir / Volver |

*(Todas las teclas de modalidad son personalizables por perfil en **Ajustes**).*

---

## Empaquetado y CI/CD

### Empaquetado Local
```powershell
# Paquete Windows MSIX (sideload o firmado con -CertificatePath)
powershell -ExecutionPolicy Bypass -File tools/PackageRelease.ps1 -Target WindowsMsix

# Paquetes Android (requiere workload android)
powershell -ExecutionPolicy Bypass -File tools/PackageRelease.ps1 -Target AndroidApk
powershell -ExecutionPolicy Bypass -File tools/PackageRelease.ps1 -Target AndroidAab
```

### Pipelines en GitHub Actions
- **[CI — Build & Tests](.github/workflows/ci.yml)**: En cada `push` y `pull_request`, ejecuta las 50 pruebas con recolección de cobertura (`coverlet.collector` + `.trx`) en `ubuntu-latest` y compila el binario Release de Windows MAUI en `windows-latest`.
- **[Release Packaging](.github/workflows/release-package.yml)**: En tags `v*.*.*` o ejecución manual (`workflow_dispatch`), genera y sube artefactos **Windows MSIX** y **Android APK/AAB** (con firma automática opcional mediante secretos de repositorio).

---

## Stack Tecnológico

| Área | Tecnologías |
| :--- | :--- |
| **Lenguaje & Runtime** | C# 14, .NET 10 (`net10.0`, `net10.0-windows10.0.19041.0`, `android`, `ios`, `maccatalyst`) |
| **UI & Arquitectura** | .NET MAUI (XAML SourceGen), MVVM (`CommunityToolkit.Mvvm 8.4`), `Microsoft.Maui.Graphics` |
| **Datos & Persistencia** | SQLite (`Microsoft.Data.Sqlite`), migraciones versionadas, `System.Text.Json`, CSV RFC 4180 |
| **Audio** | `Plugin.Maui.Audio 4.0`, síntesis PCM WAV 16-bit/44.1 kHz, normalización RMS en C# |
| **Calidad & DevOps** | xUnit, Coverlet, GitHub Actions, MSIX, Android APK/AAB |
