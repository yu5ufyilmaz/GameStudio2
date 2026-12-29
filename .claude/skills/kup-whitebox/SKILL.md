---
name: kup-whitebox
description: Sins Unveiled için küplerden oluşan whitebox seviye kuralları, oyuncu ölçüleri ve kontrol listesi. Yeni seviye, oda ya da mekân tasarlarken, whitebox sahne kurarken veya incelerken kullan.
---

# Küp whitebox

Whitebox bu projede yalnızca küplerden oluşan bir sahne demektir. Amacı iki sorunun cevabını bulmaktır:
ana objeler nerede duracak ve seviye eğlenceli mi? Güzel görünmesi beklenmez.

## Kesin kurallar

- Yalnızca Unity küpü kullan. Model, doku, arazi, süs, detaylı prop koyma.
- Merdiven de küplerden yapılır (basamak en fazla 0,3 m) ya da eğilmiş tek küp rampadır (en fazla 30 derece).
- Açık dünya yok. Küçük alan, yoğun içerik.
- Bir küpün oynanışta görevi yoksa sahneden çıkar.
- Bitmiş görünmesi için zaman harcama. Oda yürünür hale gelir gelmez denenir.

## Renkler

| Renk | Anlamı |
|---|---|
| Gri | Duvar, zemin, tavan |
| Mavi | Siper |
| Sarı | Etkileşim (kapı, vana, telefon, silah) |
| Kırmızı | Düşman doğma noktası |
| Yeşil | Çıkış, sonraki hedef |
| Mor | Cutscene ya da event tetikleyicisi |
| Beyaz | 1,8 m insan ölçek küpü |

## Oyuncu ölçüleri

Kodu değiştiren biri olduysa önce `ThirdPersonController.cs` ve oyuncunun CharacterController ayarlarından doğrula.

- Boy 1,8 m, yarıçap 0,28 m, göz yüksekliği yaklaşık 1,6 m
- Yürüme 2 m/s, koşma 5,3 m/s
- Çıkabildiği basamak 0,5 m, eğim 45 derece
- Zıplama ve eğilme oynanışta yok: ikisini de gerektiren geçiş ya da siper yapma

## Başlangıç ölçüleri

- Kapı en az 1,2 x 2,2 m, çatışmalı alana açılan kapı 1,6 m ve üstü
- Koridor en az 2 m, çatışma varsa 3 m
- Yarım siper 1,1 m, tam siper 2 m; siperler arası 3 ile 6 m
- Çatışma odasında en az iki giriş ve bir dolaşma halkası
- Tavan 3 m, büyük salon 5 ile 6 m

## Teslim etmeden önce

1. Başlangıçtan çıkışa yol var mı, kilitli kapının anahtarı kapının arkasında kalmıyor mu?
2. Her yeni mekanik önce güvenli yerde öğretiliyor mu?
3. En yoğun andan önce nefes alma anı var mı?
4. Oyuncu her odaya girince nereye gideceğini üç saniyede anlıyor mu?
5. Cutscene ve event kutuları doğru yerde mi, oyuncu onları atlayabiliyor mu?
6. Unity içinde denenmeyen her şeyi "denenmedi" diye yaz.
