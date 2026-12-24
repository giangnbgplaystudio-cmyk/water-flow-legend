# Tia rò chất lỏng

Mỗi chất có **một** prefab: `Res/Prefabs/FX/Leak/VFX_Leak_<chất>.prefab`, dùng chung cho đầu ống cứng và đầu vòi mềm.
`LeakFx.OnSpawn` tự xoay tia theo hướng miệng ống và chỉnh cỡ theo bề rộng miệng.
Prefab được nối qua field `leakFxPrefab` của `Res/Data/Liquids/liquid_<chất>.asset`. Chất pha dùng tia của chất đầu tiên.

Công thức theo `VFX_Hose_*` gốc của Flow Legends, chỉ dùng hạt nhỏ, không dùng hình toé vẽ sẵn:

- **Muzzle**: vài trăm hạt li ti mỗi giây ở miệng ống, sống 0.2–0.3 s, kéo dài theo hướng bay.
- **Mass**: hạt tròn phẳng chồng nhau thành dòng chất lỏng hoặc cụm khí, có viền sáng. `gravity` âm = bay lên.
- **Drops**: giọt văng rơi theo trọng lực.
- Lớp riêng từng chất: bong bóng, đá vụn, váng xăng nhiều màu, hạt bay lượn.

Lửa và bọt đặc theo video gameplay Flow Legends (lửa: ngọn vàng + khói; bọt: cụm trắng rơi).

| Chất | Tia rò |
|---|---|
| water | Nước sủi ngắn sát miệng, văng vài giọt to |
| hotwater | Nước đỏ hồng sủi mạnh, luồng hơi trắng bay lên |
| gas | Cụm hơi vàng phì mạnh, hạt vàng bay lên |
| fire | Ngọn lửa lớn, nhiều tàn lửa, khói nâu mỏng |
| air | Luồng hạt trắng dài và nhanh, cụm hơi viền xanh nhạt |
| cold | Nước xanh kèm đá vụn văng ra |
| xang | Tia nâu loãng nhanh, váng óng nhiều màu ở miệng, giọt hổ phách |
| oil | Dòng nâu sẫm sánh, chậm, đốm ánh vàng, giọt nặng |
| honey | Khối vàng rất đặc trào chậm, giọt to, lấp lánh |
| chocolate | Dòng nâu dày, chậm, giọt to |
| paint | Dòng xanh ngọc, bắn tung toé nhiều giọt to nhỏ |
| milk | Dòng trắng kem mịn, giọt trắng tròn |
| soap | Bọt hồng đùn ra, bong bóng to nhỏ bay lên |
| foam | Cụm bọt lớn trắng hồng rơi xuống |
| soda | Phun mạnh xanh bạc hà, sủi bọt li ti |

Sửa: chỉnh trực tiếp prefab, hoặc sửa `Layers()` trong `Deploy/Editor/Elements/LeakFxBuilder.cs` rồi chạy menu
**Water Flow/Build Leak FX (15 liquids)**. Menu dựng lại cả 15 prefab, **ghi đè chỉnh tay**.
Texture hạt: `Res/VFX/Leak/leak_*.png`.

Dấu "!" ở chỗ rò: tắt mặc định, bật lại bằng `Show Badge` trên component LeakFx của prefab.
