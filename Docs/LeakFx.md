# Tia rò chất lỏng

Mỗi chất có **một** prefab: `Res/Prefabs/FX/Leak/VFX_Leak_<chất>.prefab`, dùng chung cho đầu ống cứng và đầu vòi mềm.
`LeakFx.OnSpawn` tự xoay tia theo hướng miệng ống và chỉnh cỡ theo bề rộng miệng.
Prefab được nối qua field `leakFxPrefab` của `Res/Data/Liquids/liquid_<chất>.asset`. Chất pha dùng tia của chất đầu tiên.

Tham khảo hành vi rò từ video gameplay Flow Legends (lửa: ngọn vàng + khói đen; bọt: cụm trắng rơi; xăng: tia óng nhiều màu + bọt nhỏ).

| Chất | Tia rò |
|---|---|
| water | Nước sủi ngắn sát miệng, văng vài giọt to |
| hotwater | Tia nước hồng, hơi nước trắng bốc lên |
| gas | Gốc lửa xanh, ngọn vàng cam, **khói đen** cuộn lên, tàn lửa |
| fire | Ngọn lửa lớn, nhiều tàn lửa, khói nâu mỏng |
| air | Vệt gió nhanh, cụm hơi trong |
| cold | Sương trắng xanh chìm xuống, bông tuyết |
| xang | Tia vàng nâu loãng, váng óng nhiều màu ở miệng, hơi xăng |
| oil | Dòng vàng sánh, giọt to, lấp lánh |
| honey | Rất đặc, chảy chậm, lấp lánh |
| chocolate | Dòng nâu dày, giọt sẫm |
| paint | Bắn tung toé nhiều sắc độ |
| milk | Dòng trắng kem, giọt văng |
| soap | Phun bọt, bong bóng to nhỏ bay lên |
| foam | Cụm bọt lớn trắng hồng rơi xuống |
| soda | Phun mạnh, sủi bọt li ti |

Sửa: chỉnh trực tiếp prefab, hoặc sửa `Layers()` trong `Deploy/Editor/Elements/LeakFxBuilder.cs` rồi chạy menu
**Water Flow/Build Leak FX (15 liquids)**. Menu dựng lại cả 15 prefab, **ghi đè chỉnh tay**.
Texture hạt: `Res/VFX/Leak/leak_*.png`.

Dấu "!" ở chỗ rò: tắt mặc định, bật lại bằng `Show Badge` trên component LeakFx của prefab.
