# Tia rò Plumber Rush

Mỗi chất có **một** prefab: `Res/Prefabs/PlumberRush/FX/Leak/vfx_leak_<chất>.prefab`, dùng chung cho đầu ống cứng và đầu vòi mềm.
`FLLeakFx2D.OnSpawn` tự xoay tia theo hướng miệng ống và chỉnh cỡ theo bề rộng miệng.
Prefab được nối qua field `leakFxPrefab` của `PRLiquid_<chất>`. Chất pha dùng tia của chất đầu tiên.

Tham khảo hành vi rò từ video gameplay Flow Legends (lửa: ngọn vàng + khói đen; bọt: cụm trắng rơi; xăng: tia óng nhiều màu + bọt nhỏ).

| Chất | Tia rò |
|---|---|
| water | Tia nước xanh trắng + dòng nước (bản đã duyệt) |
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

Sửa: chỉnh trực tiếp prefab, hoặc sửa `Layers()` trong `Deploy/Editor/PlumberRush/PRLeakFxBuilder.cs` rồi chạy menu
**FlowLegend/Plumber Rush/Build Leak FX (15 liquids)**. Menu dựng lại cả 15 prefab, **ghi đè chỉnh tay**.
Texture hạt: `Res/VFX/PlumberRush/Leak/leak_*.png`.
