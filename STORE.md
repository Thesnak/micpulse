# النشر على Microsoft Store

## 1. الحساب والاسم
1. سجّل في Partner Center: https://partner.microsoft.com/dashboard (حساب Individual).
2. **Apps and games ← New product ← MSIX app** واحجز الاسم `MicPulse`.

## 2. بناء الحزمة ببياناتك
من **Product management ← Product identity** انسخ القيم الثلاثة:
```powershell
pwsh -File build.ps1 -Name "<Package/Identity/Name>" -Publisher "<Package/Identity/Publisher>" -PublisherName "<PublisherDisplayName>"
```
الناتج: `build/MicPulse.msix`. المتجر هو اللي بيوقّعه.

## 3. صفحات الـ Submission
| الصفحة | تعمل إيه |
|---|---|
| Pricing and availability | Free، كل الأسواق |
| Properties | Category: Utilities & tools. رابط Privacy policy = رابط `PRIVACY.md` على GitHub |
| Age ratings | جاوب الاستبيان (مفيش محتوى حساس) |
| Packages | ارفع `MicPulse.msix` |
| Store listings | English و Arabic، النصوص تحت، والصور `docs/store.png` و `docs/store-ar.png` |
| Submission options | مبرر `runFullTrust` وملاحظات المراجع |

## 4. النصوص
**Short description**
> Battery, noise cancellation and disconnect alerts for your Lark A1 wireless mic.

**Description**
> See each mic's battery on your desktop, taskbar and tray. Get an on-screen alert when a mic disconnects or runs low while you record. Switch noise cancellation, mute, mono/stereo and tone, see battery history, and check the live level. Optional warnings for clipping and silence. Requires a Hollyland Lark A1 with its USB-C receiver. Unofficial app, not affiliated with or endorsed by Hollyland.

**الوصف بالعربي**
> اعرف بطارية كل ميك من الديسكتوب والـ taskbar، وخد تنبيه لو المايك فصل أو البطارية ضعفت وانت بتسجل. تحكم في عزل الضوضاء والكتم ونغمة الصوت. يحتاج Hollyland Lark A1 بالريسيفر USB-C. تطبيق غير رسمي وغير تابع لشركة Hollyland.

**runFullTrust**
> Desktop (WPF) app that communicates with a USB HID wireless microphone receiver.

**Notes for certification**
> Requires a Hollyland Lark A1 USB-C receiver to show data. Without it the app shows "Plug in the receiver". Closing the window keeps the tray icon running; choose Exit from its menu to quit.

## مخاطر الرفض
- اسم "Lark A1" علامة تجارية لـ Hollyland. الأفضل تاخد موافقتهم.
- المراجع مش هيبقى معاه الجهاز، فأرفق رابط فيديو قصير في ملاحظات المراجعة.

## لسه متجربش
- تثبيت ملف الـ MSIX نفسه. قبل الرفع ممكن تفحصه بـ Windows App Certification Kit.
- ميكين متصلين في نفس الوقت.
