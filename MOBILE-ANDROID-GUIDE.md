# Last Shutter: Twin Wings — Android APK (ဖုန်းဖြင့်သီးသန့် လမ်းညွှန်)

**v24 · Co-op ပါဝင်သော Android APK · PC မလိုဘဲ ဖုန်းဖြင့်သီးသန့် အလုပ်လုပ်နိုင်သည်**

ဤလမ်းညွှန်တွင် PC မရှိဘဲ ဖုန်း browser ဖြင့်သီးသန့် အလုပ်လုပ်နိုင်သည့် အဆင့်များကို ဖော်ပြထားသည်။ GitHub Actions သည် Unity 6000.7.0f1 (project က pin ထားသည့် version အတူတူပင်) ဖြင့် APK ကို build ပေးမည်။

> **နည်းလမ်း အသစ် (2026-12)** — Unity က license.unity3d.com တွင် Personal `.alf` offline activation ကို ဖျက်သိမ်းလိုက်သဖြင့် `.alf → .ulf → UNITY_LICENSE` နည်းလမ်းဟောင်းကို မသုံးတော့ပါ။ workflow အသစ်က GameCI action များကို ကျော်ပြီး Unity ရဲ့ official **Licensing Client** ကို unityci editor docker image ထဲမှာ တိုက်ရိုက် run ကာ `UNITY_EMAIL` / `UNITY_PASSWORD` secret နှစ်ခုဖြင့် Personal license ကို activate လုပ်ပါသည် — `.ulf` မလို · serial မလို · PC မလိုပါ။

## ဘာတွေ ပြောင်းလဲထားလဲ (Developer notes)

| အပိုင်း | အလုပ်လုပ်ပုံ |
|---|---|
| License | GameCI မသုံးတော့ပါ — official `Unity.Licensing.Client --activate-all --include-personal` ကို `unityci/editor:ubuntu-6000.7.0f1-android-4` image ထဲမှာ တိုက်ရိုက် run သည် ( UNITY_EMAIL / UNITY_PASSWORD only ) |
| Networking | `CoopNetClient` တွင် ရှိပြီးသား native `ClientWebSocket` path (Editor test panel အတွက် ရေးထားသည့် `NativeSocket`) ကို Android အထိ ချဲ့ထားသည် — Cloudflare relay protocol (Wire 22) အပြောင်းအလဲ မရှိ |
| Lobby | အတွင်းပိုင်း lobby sheet (အမည်၊ character, Solo/Create/Join, endings 0/4, language, graphics quality, server) — browser lobby အစား |
| Touch controls | `TouchHud24.cs` — touch.js (v19-v23) ၏ native ပုံစံ: joystick, look-drag, mode/flags pill များ, Tools tray, Mark ghost, objective bar, field notes panel |
| World tap | world-tap21.js အတိုင်း tap/hold gesture (230ms hold · 9px slop · 900ms tap window — `TwRead21` semantics အပြောင်းအလဲ မရှိ) |
| Packets | `PacketIO` — Android တွင် WebGL ကဲ့သို့ `Resources/TwinWingPackets/` မှ ဖတ်သည် (build script က StreamingAssets မှ ယူ၍ ခေတ္တ ထည့်ပေးသည်) |
| Quality | `TwinWebQuality` v22 preset (Smooth/Balanced/Detail) + adaptive frame policy အလုပ်လုပ်သည် |
| Settings | IL2CPP, ARM64, minSdk 26, landscape, INTERNET permission, self-signed keystore |

## အဆင့် ၁ — Secrets ထည့်ခြင်း (တစ်ကြိမ်သာ)

1. Unity ID မရှိသေးပါက https://id.unity.com တွင် **အခမဲ့** register လုပ်ပါ (Personal license အခမဲ့)
2. GitHub repo → **Settings** → **Secrets and variables** → **Actions** → **New repository secret**
3. Name — `UNITY_EMAIL` · Secret — Unity account email → **Add secret**
4. ထပ်လုပ် — Name — `UNITY_PASSWORD` · Secret — Unity account password → **Add secret**

> ဤ repo တွင် secret နှစ်ခုလုံး ထည့်ပြီးသားဖြစ်ပါသည် — အဆင့် ၁ ကို ထပ်လုပ်စရာ မလိုတော့ပါ။

## အဆင့် ၂ — APK Build လုပ်ခြင်း

1. **Actions** tab → **"Android APK — Last Shutter: Twin Wings"** → **Run workflow**
2. ပထမ build က **45-90 မိနစ်** ခန့်ကြာမည် (docker image pull + asset import + IL2CPP compile); နောက် build များက Library/Gradle cache ကြောင့် ပိုမြန်မည်
3. အောင်မြင်ရင် run ထဲမှ **Artifacts** → **LastShutter-TwinWings-APK** download
4. Zip ဖွင့် → `LastShutter-TwinWings.apk` → ဖွင့် install လုပ်ပါ
   - "Install unknown apps" permission တောင်းပါက Chrome/Files app အတွက် ခွင့်ပြုပါ

> APK သည် self-signed ဖြစ်သည် (Play Store မဟုတ်)။ Keystore ကို Actions cache မှာ သိမ်းထားလို့ နောက် build တွေက update အနေနဲ့ တိုက်ရိုက် install လုပ်နိုင်မည်။

## ဂိမ်းကစားနည်း (Android)

- **တစ်ကိုယ်တော် (Solo)** — lobby မှာ `SOLO SHIFT` နှိပ် → `Begin shift` နှိပ်ပြီး ကစား
- **Co-op (၂ ယောက်)** —
  1. ဖုန်း (၁) — `CREATE ROOM` → စာလေးလုံး code ရမည် (ဥပမာ `K7P2`)
  2. ဖုန်း (၂) — code ထည့် → `JOIN` → host မှ `START SHIFT` နှိပ်
- **တိုက်ခိုင်မှု** — room code သည် version တူရမည် (v24 APK ↔ v23 web — Wire 22 protocol တူသဖြင့် APK နှင့် browser ဖြင့် တွဲကစားနိုင်သည်)
- **ကွန်မွျးကျပ်** — relay သည် ၃၀ စက္ကန့် reconnect hold ရှိသည်
- Touch controls — ဘယ်ဘက် joystick သွား | ညာဘက် drag ကြည့် | ညာဘက် pill များ action | **Tools** နှိပ်ပြီး ထပ်ဆောင်း ခလုတ်များ

## ပြဿနာ ဖြေရှင်းချက်

| ပြဿနာ | ဖြေရှင်းနည်း |
|---|---|
| "UNITY_EMAIL / UNITY_PASSWORD secret is missing" | Settings → Secrets → Actions တွင် name မှန်မှန် (စာလုံးအကြီး) ထည့်ပါ |
| Licensing Client activate မှား | Run log ထဲမှာ "Activate Personal license" အပိုင်းကို ဖတ်ပါ — email/password မှန်လား ပြန်စစ်ပါ |
| "Unity.Licensing.Client not found" | docker image tag နဲ့ Unity version ကိုက်မှန်း စစ်ပါ (ubuntu-6000.7.0f1-android-4) |
| HTTP 429 build error | Gradle mirror init script ပါလာမှန်း Run log မှာ စစ်ပါ — ပြီးသားဖြစ်သင့်သည် |
| Install မရ | "Install unknown apps" ခွင့်ပြုပါ; Android 8.0+ (API 26+) လိုအပ်သည် |
| Update install မရ | Signature ပြောင်းနေလျင် အရင် APK ဖျက်ပြီး ပြန် install လုပ်ပါ |

## ကန့်သတ်ချက်များ

- **Voice chat** — browser version မှာလည်း browser ဖြင့်ဖြစ်သည်; APK တွင် quick pings (X/B/R/T/Space) သာ ရှိသည် — ဖုန်း call app ဖြင့် တွဲသုံးနိုင်သည်
- **Performance** — ပထမ scene load သည် mobile အတွက် များနိုင်သည်; Graphics quality ကို **Smooth** ရွေးပါ
- **-twinQA build** — publish မလုပ်ရ (CI build တွင် QA flag မပါ)
