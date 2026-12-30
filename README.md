# Issız Orman

**Unity `6000.3.20f1` (URP `17.3.0`, `Forward+` & `GPU Resident Drawer`)** ile geliştirilen, Türk mitolojisi atmosferine sahip 3D izometrik Aksiyon-Macera dikey kesit demosu *(Unity Bootcamp Bitirme Projesi)*.

---

## Oynanış Videosu & Görsel Vitrin

[![Issız Orman — Oynanış Önizlemesi](.github/media/hero_preview.gif)](https://github.com/arif-sahin/Issiz-Orman/releases/download/v1.0-bootcamp/IssizOrman_Gameplay_Demo.mp4)

> **▶ [Tam Oynanış Demosunu İzle / İndir (03:40 — HD Sesli MP4)](https://github.com/arif-sahin/Issiz-Orman/releases/download/v1.0-bootcamp/IssizOrman_Gameplay_Demo.mp4)** · *(Release: [`v1.0-bootcamp`](https://github.com/arif-sahin/Issiz-Orman/releases/tag/v1.0-bootcamp))*

| Ana Menü (UI Kit v3 · `Philosopher`) | Göktürkçe Yazıt Çözümleme (`NotoSansOldTurkic`) |
| :---: | :---: |
| ![Ana Menü](.github/media/shot_01_main_menu.jpg) | ![Göktürkçe Yazıt](.github/media/shot_02_rune_decode.jpg) |
| **Kut Sunağı — Lütuf & Çakal Dişi Takası** | **Kuzey Harabe Geçidi & Boz Alaca Boss Arenası** |
| ![Kut Sunağı](.github/media/shot_03_kut_shrine.jpg) | ![Boz Alaca Boss](.github/media/shot_04_boss_arena.jpg) |

---

## Öne Çıkan Sistemler ve Mimari

- **Doğrusal 3 Vuruşlu Kılıç Kombo & Stilize VFX (`Scripts/Player/`, `Scripts/Visuals/`):** Yeni Input System (`WASD` + fare yönlendirmesi), sıfır-GC `MeleeComboStateMachine` (öncelikli giriş tamponu: `Dash > Skill > Attack`), kırpılmış Humanoid animasyon akışı (`HeroAnimationEventRelay`), kaçınma taklası (*Dodge Roll*), açılabilir **Kut Darbesi** alan yeteneği, darbe duraksaması (`HitStopManager`) ve Bloom-güvenli kaligrafik kesik/şerit VFX (`SwordSlashVfxController`).
- **2.5× Derin Orman & Akıllı Kurt Sürü YZ (`Scripts/AI/`):** `260m × 270m` Unity Terrain, 4 yan keşif bölgesi, `+42m` uzatılmış Kuzey Harabe Geçidi, `NavMeshSurface` + dinamik `NavMeshObstacle` barikatlar, saldırı jetonlu ve kanat alma davranışlı `WolfPackCoordinator` + `JackalAI`, mesafe bazlı `EnemySimulationLod` ve çok fazlı **Boz Alaca (Alfa Kurt)** Boss karşılaşması (`AlphaBossController`).
- **Gövde-Koruyan Ağaç Dither & Yaşayan Atmosfer (`Shaders/`, `Scripts/Core/`, `Scripts/Visuals/`):** Özel 3-pass URP `StylizedTreeOcclusionDither.shader` (`406+` çamda alt gövde `%100` katı, üst taç Bayer 4×4 ile yumuşak dither) + `CameraOcclusionFader`, `CameraLayerCulling`, `GpuResidentOptOut`, gökyüzü kuzgun sürüsü (`ForestSkyCrows`) ve `ForestAmbientLife`.
- **Stilize UI Kit v3 & Göktürk Yazıtları (`Scripts/UI/`, `Scripts/Data/`):** *Obsidyen & Bronz Çizgi* görsel dili (`Sprites_V3_Stylized`), tek imza tipografi **`Philosopher`** (tam Türkçe SDF) + `NotoSansOldTurkic` Göktürkçe çözümleme katmanı (`RuneDecodeOverlay`), `TR / EN` canlı dil desteği, atomik JSON otomatik kayıt (`SaveManager`), ufuk pusulası (`HorizonCompassWidget`), **Kut Sunağı** (`KutBlessingShrine`) ve birleşik Ayarlar modalı (`DarkFantasyAudioModal`).
- **3D Uzamsal ve Adaptif CC0 Ses (`Scripts/Audio/`):** Keşif, çatışma ve Boss durumlarına göre katmanlanan `AudioManager`, uzamsal kurt ulumaları (`AmbientHowlEmitter`) ve 8 bölgesel 3D ortam ses cebi (`RegionalAmbientAudioZone`).

---

## Kurulum ve Çalıştırma

> **Önemli (3. Parti Ücretsiz Asset Store / Fab Paketleri):** Standart EULA gereği projede kullanılan aşağıdaki **2 ücretsiz çevre paketi** bu public repoya dahil edilmemiştir. Sahneyi tam prop'larıyla açmak için Unity **Package Manager / Fab** üzerinden projeye içe aktarmanız gerekir:
> 1. **Low Poly Nature — Lush and Diverse Environments** (*Vertex Rage Studio* — Ücretsiz) → `Assets/VertexRageStudio/`
> 2. **FANTASTIC — Dungeon Pack (URP)** (*Tidal Flask Studios* — Ücretsiz Fab/Asset Store) → `Assets/Fantastic Dungeon Pack/`

1. Bu repoyu klonlayın ve **Unity Hub** üzerinden `Unity 6000.3.20f1` ile açın.
2. Yukarıdaki ücretsiz Asset Store / Fab paketlerini içe aktarın.
3. `Assets/_Project/Scenes/ForestPath_Main.unity` sahnesini açıp **Play** tuşuna basın.

---

## Kontroller (Klavye + Fare)

| Girdi | Eylem |
| :--- | :--- |
| `W A S D` / Yön Tuşları | Hareket |
| `Sol Tık` | Fare yönüne 3 vuruşlu kılıç kombosu |
| `Space` / `Left Shift` | Kaçınma taklası (*Dodge Roll*) |
| `Sağ Tık` / `F` | Kut Darbesi alan yeteneği *(Sunakta açıldıktan sonra)* |
| `E` | Kamp Ateşi, Kut Sunağı, Yazıt ve Kuzey Sunak etkileşimi |
| `Q` | Şifa İksiri |
| `Tab` / `I` | Heybe (Envanter) |
| `Esc` | Duraklatma ve Ayarlar menüsü |

---

## Klasör Yapısı (`Assets/_Project/`)

```text
Assets/_Project/
├── Animations/      # Humanoid karakter ve kurt Animator Controller tanımları
├── Art/             # Özel materyaller, karakter/silah/prop modelleri, VFX ve UI Kit v3
├── Data/            # Düşman, silah, eşya, UI kimlik ve Göktürkçe hikâye ScriptableObject'leri
├── Prefabs/         # Oyuncu, düşman, etkileşim, prop, tuzak ve UI prefab'ları
├── Resources/       # CC0 ses kütüphanesi, Philosopher & Old Turkic SDF fontları, slash VFX maskeleri
├── Scenes/          # ForestPath_Main.unity, TerrainData ve OcclusionCulling verisi
├── Shaders/         # StylizedTreeOcclusionDither.shader (URP 17 AlphaTest + Bayer 4x4)
└── Scripts/
    ├── AI/          # WolfPackCoordinator, JackalAI, AlphaBossController, ForestWolfSpawner, EnemySimulationLod
    ├── Audio/       # Adaptif müzik, uzamsal uluma ve bölgesel 3D ortam ses cepleri
    ├── Core/        # Kamera, dither/culling, sağlık, kayıt (SaveManager) ve oyun durumu
    ├── Data/        # ScriptableObject şemaları, TR/EN yerelleştirme ve Göktürkçe transliteratör
    ├── Editor/      # Geliştirme ve font/animasyon üretim yardımcıları
    ├── Player/      # Hareket, MeleeComboStateMachine, PlayerCombat, envanter ve etkileşim
    ├── UI/          # Menü, HUD, pusula, yazıt çözümleme ve Ayarlar modalı
    ├── Visuals/     # Karakter rig, animasyon olay köprüsü, SwordSlashVfxController, ForestAmbientLife, ForestSkyCrows
    └── World/       # Kamp ateşi, Kut Sunağı, Kuzey Sunak, barikat, ganimet ve tuzaklar
```
