# Issız Orman

**Unity `6000.3.20f1` (URP `17.3.0`)** ile geliştirilen, Türk mitolojisi atmosferine sahip 3D izometrik Aksiyon-Macera prototipi *(Unity Bootcamp Bitirme Projesi)*.

---

## Öne Çıkan Sistemler ve Mimari

- **3D Savaş ve Karakter Kontrolü (`Scripts/Player/`):** Yeni Input System (`WASD` + Fare/Pointer birleşik yönlendirme), 3 aşamalı yakın dövüş kombosu, kaçınma taklası (*Dodge Roll*), açılabilir **Kut Darbesi** alan yeteneği ve darbe duraksaması (`HitStopManager`).
- **Koordineli Sürü Yapay Zekâsı (`Scripts/AI/`):** `com.unity.ai.navigation` (`NavMeshSurface` + dinamik `NavMeshObstacle` oyma) üzerinde çalışan `JackalAI` ve aynı anda saldıran düşman sayısını dengeleyen saldırı jetonu yöneticisi (`JackalPackCoordinator`), artı 2 fazlı **Alfa Kurt** karşılaşması.
- **Atmosfer, Kamera ve Seçici Gölgeleme (`Scripts/Core/`):** Önbellekli dünya sınırları (`WorldBounds`) üzerinden çalışan hayalet-gölgesiz `CameraOcclusionFader`, soğuk ay ışığı ve sıcak kamp ateşi odakları.
- **Dünya Etkileşimi ve Kut Sunağı (`Scripts/World/`, `Scripts/UI/`):** Canlı kamp ateşi dioramalı ana menü, kayıt/dinlenme noktaları (`CampfireShrine`), lütuf seçimi ve ganimet takası sunan **Kut Sunağı** (`KutBlessingShrine`), kırılabilir barikatlar ve yazıt taşları (`LoreSign`).
- **3D Uzamsal ve Adaptif Ses (`Scripts/Audio/`):** Keşif, çatışma ve Boss durumlarına göre katmanlanan `AudioManager`.

---

## Kurulum ve Çalıştırma

> **Önemli (3. Parti Ücretsiz Asset Store Paketleri):** Unity Asset Store Standart EULA gereği projede kullanılan aşağıdaki **2 ücretsiz paket** bu public repoya dahil edilmemiştir. Sahneyi açmadan önce Unity **Package Manager (`Window -> Package Manager -> My Assets`)** üzerinden projeye içe aktarmanız gerekir:
> 1. **Low Poly Nature — Lush and Diverse Environments** (*Vertex Rage Studio* — Ücretsiz) → `Assets/VertexRageStudio/`
> 2. **Human Basic Motions FREE** (*Kevin Iglesias* — Ücretsiz) → `Assets/Kevin Iglesias/`

1. Bu repoyu klonlayın ve **Unity Hub** üzerinden `Unity 6000.3.20f1` ile açın.
2. Yukarıdaki iki ücretsiz Asset Store paketini içe aktarın.
3. `Assets/_Project/Scenes/ForestPath_Main.unity` sahnesini açıp **Play** tuşuna basın.

---

## Kontroller (Klavye + Fare)

| Girdi | Eylem |
| :--- | :--- |
| `W A S D` / Yön Tuşları | Hareket |
| `Sol Tık` | Fare yönüne kılıç kombosu |
| `Space` / `Left Shift` | Kaçınma taklası (*Dodge*) |
| `Sağ Tık` / `F` | Kut Darbesi yeteneği *(Sunakta açıldıktan sonra)* |
| `E` | Kamp Ateşi, Kut Sunağı ve Yazıt etkileşimi |
| `Q` | Şifa İksiri |
| `Esc` | Duraklatma menüsü |

---

## Klasör Yapısı (`Assets/_Project/`)

```text
Assets/_Project/
├── Animations/      # Karakter ve kurt Animator Controller tanımları
├── Art/             # Özel materyaller, karakter/silah modelleri ve Türkçe destekli UI fontları
├── Data/            # Düşman, eşya ve yazıt ScriptableObject verileri
├── Prefabs/         # Oyuncu, düşman, etkileşim ve UI prefab'ları
├── Scenes/          # ForestPath_Main.unity ve pişirilmiş NavMesh verisi
└── Scripts/
    ├── AI/          # Sürü koordinatörü ve düşman durum makinesi
    ├── Audio/       # Adaptif müzik ve 3D uzamsal ses yönetimi
    ├── Core/        # Kamera, sağlık, oyun durumu ve görüş hattı sistemleri
    ├── Data/        # ScriptableObject veri şemaları
    ├── Editor/      # Geliştirme ve doğrulama yardımcıları
    ├── Player/      # Hareket, dövüş, envanter ve etkileşim
    ├── UI/          # Menü, HUD ve Kut Sunağı arayüzü
    ├── Visuals/     # Karakter görsel rig ve animasyon olay köprüsü
    └── World/       # Sunaklar, barikatlar, ganimetler ve tuzaklar
```
