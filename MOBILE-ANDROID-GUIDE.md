# Last Shutter: Twin Wings — Android APK (ဖုန်းဖြင့်သီးသန့် လမ်းညွှန်)

**v24 · Co-op ပါဝင်သော Android APK · PC မလိုဘဲ ဖုန်းဖြင့်သီးသန့် အလုပ်လုပ်နိုင်သည်**

ဤလမ်းညွှန်တွင် PC မရှိဘဲ ဖုန်း browser ဖြင့်သီးသန့် အလုပ်လုပ်နိုင်သည့် အဆင့်များကို ဖော်ပြထားသည်။ GitHub Actions သည် Unity 6000.7.0f1 (Windows build အတွက် အသုံးပြုသော version အတူတူပင်) ဖြင့် APK ကို build ပေးမည်။

## ဘာတွေ ပြောင်းလဲထားလဲ (Developer notes)

| အပိုင်း | အလုပ်လုပ်ပုံ |
|---|---|
| Networking | `CoopNetClient` တွင် ရှိပြီးသား native `ClientWebSocket` path (Editor test panel အတွက် ရေးထားသည့် `NativeSocket`) ကို Android အထိ ချဲ့ထားသည် — Cloudflare relay protocol (Wire 22) အပြောင်းအလဲ မရှိ |
| Lobby | အတွင်းပိုင်း lobby sheet (အမည်၊ character, Solo/Create/Join, endings 0/4, language, graphics quality, server) — browser lobby အစား |
| Touch controls | `TouchHud24.cs` — touch.js (v19-v23) ၏ native ပုံစံ: joystick, look-drag, mode/flags pill များ, Tools tray, Mark ghost, objective bar, field notes panel |
| World tap | world-tap21.js အတိုင်း tap/hold gesture (230ms hold · 9px slop · 900ms tap window — `TwRead21` semantics အပြောင်းအလဲ မရှိ) |
| Packets | `PacketIO` — Android တွင် WebGL ကဲ့သို့ `Resources/TwinWingPackets/` မှ ဖတ်သည် (build script က StreamingAssets မှ ယူ၍ ခေတ္တ ထည့်ပေးသည်) |
| Quality | `TwinWebQuality` v22 preset (Smooth/Balanced/Detail) + adaptive frame policy အလုပ်လုပ်သည် |
| Settings | IL2CPP, ARM64, minSdk 26, landscape, INTERNET permission, self-signed keystore |

## အဆင့် ၁ — Unity Activation File ယူခြင်း (တစ်ကြိမ်သာ)

1. ဖုန်း browser ဖြင့် ဤ repo ကို ဖွင့်ပါ → **Actions** tab
2. ဘယ်ဘက်စာရင်းတွင် **"One-time: Request Unity Activation File (.alf)"** ကို နှိပ်ပါ
3. **Run workflow** → **Run workflow** (branch default အတိုင်း) နှိပ်ပါ
4. Run ပြီးရုံး (~2 မိနစ်) → run ကို နှိပ် → **Artifacts** အောက်မှ **UnityActivationFile** ကို download လုပ်ပါ
5. Zip ကို ဖွင့်ပါ → `Unity_lic.alf` ဖိုင် ရပါမည် (ဖုန်း Files app တွင်)

> Unity ID မရှိသေးပါက https://id.unity.com တွင် **အခမဲ့** register လုပ်ပါ။ Personal license မှာ အခမဲ့ဖြစ်သည်။

## အဆင့် ၂ — .alf ကို .ulf အဖြစ် ပြောင်းခြင်း (တစ်ကြိမ်သာ)

1. ဖုန်း browser ဖြင့် **https://license.unity3d.com/manual** ကို ဖွင့်ပါ
2. Unity account ဖြင့် sign in လုပ်ပါ
3. **Browse** → `Unity_lic.alf` ကို upload လုပ်ပါ
4. License အမျိုးအစား — **Personal** ကို ရွေးပါ (survey မေးပါက ဖြေပါ)
5. `Unity_v6000.x.xxxx.ulf` ဖိုင်ကို download လုပ်ပါ

## အဆင့် ၃ — UNITY_LICENSE secret ထည့်ခြင်း (တစ်ကြိမ်သာ)

1. `.ulf` ဖိုင်ကို ဖုန်း text editor (ဥပမာ — Files app မှ "Open as text", ဒါမှမဟုတ် Google Play မှ အခမဲ့ text editor) ဖြင့် ဖွင့်ပါ
2. ဖိုင်၏ **content အားလုံး** (XML အစမှ အဆုံး) ကို copy လုပ်ပါ
3. GitHub repo → **Settings** → **Secrets and variables** → **Actions** → **New repository secret**
4. Name — `UNITY_LICENSE` · Secret — paste လုပ်ပါ → **Add secret**

## အဆင့် ၄ — APK Build လုပ်ခြင်း

1. **Actions** tab → **"Android APK — Last Shutter: Twin Wings"** → **Run workflow**
2. Build က **30-60 မိနစ်** ကြာမည် (Unity + IL2CPP compile)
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
| Activation workflow မေးခွန်း — `.alf` မရ | `unity-activation.log` ကို ဖတ်ပါ; ပြန် Run ကြိုးစားပါ |
| license.unity3d.com မှာ အမှား | Unity ID နဲ့ sign-in မှန်မှန်လုပ်ပါ; .alf ဖိုင် download ကြောင်း ပြန်စစ်ပါ |
| Build မှာ "UNITY_LICENSE secret is not set" | အဆင့် ၃ ကို ပြန်လုပ်ပါ (secret name မှားလျင် ပြင်ပါ) |
| Build မှာ license အမှား | `.ulf` content အားလုံး paste လုပ်ထားလား ပြန်စစ်ပါ; Unity license pages limit (၃ machine/၄၈ နာရီ) ကျော်နေလျင် Unity ID မှ ဖျက်ပြီး ပြန်လုပ်ပါ |
| Install မရ | "Install unknown apps" ခွင့်ပြုပါ; Android 8.0+ (API 26+) လိုအပ်သည် |
| Update install မရ | Signature ပြောင်းနေလျင် အရင် APK ဖျက်ပြီး ပြန် install လုပ်ပါ |

## ကန့်သတ်ချက်များ

- **Voice chat** — browser version မှာလည်း browser ဖြင့်ဖြစ်သည်; APK တွင် quick pings (X/B/R/T/Space) သာ ရှိသည် — ဖုန်း call app ဖြင့် တွဲသုံးနိုင်သည်
- **Performance** — ပထမ scene load သည် mobile အတွက် များနိုင်သည်; Graphics quality ကို **Smooth** ရွေးပါ
- **-twinQA build** — publish မလုပ်ရ (CI build တွင် QA flag မပါ)
