# RiseOn.Transition

[English](README.md) | [Tiếng Việt](GUIDE.vi.md)

## Mục lục

- [Tổng quan](#tổng-quan)
- [Yêu cầu](#yêu-cầu)
- [Cài đặt](#cài-đặt)
- [Bắt đầu nhanh](#bắt-đầu-nhanh)
- [Thành phần](#thành-phần)
- [Runtime và linking](#runtime-và-linking)
- [Lịch sử thay đổi](#lịch-sử-thay-đổi)
- [Phát triển](#phát-triển)
- [Giấy phép](#giấy-phép)

## Tổng quan

`com.riseon.transition` cung cấp các transition có thể kết hợp và cấu hình trong Inspector, áp dụng lúc chạy qua `Apply(t)` với `t` từ 0 đến 1. Các hiệu ứng được trộn quanh một giá trị nghỉ chung cho mỗi member; bên gọi cung cấp tiến độ, còn mỗi lượt chạy sở hữu phần đóng góp và vòng đời của mình.

## Yêu cầu

- Unity 6000.7.
- Odin Inspector đã được cài trong project.
- `com.riseon.serialization` 5.0.0.
- `com.riseon.core` 8.0.21 và `com.riseon.core.litmotion` 4.0.0.
- LitMotion 2.0.2, UniTask 2.5.11, UGUI 2.7.0 và Mono.Cecil 1.11.6 theo khai báo trong `package.json`.

## Cài đặt

<!-- riseon:self-install -->
"com.riseon.transition": "2.0.0"
Cài từ `https://github.com/riseongamestudio/Transition.git` hoặc chép thư mục package vào `Packages/com.riseon.transition` với `file:com.riseon.transition`; Unity phân giải các dependency đã khai báo.
<!-- /riseon:self-install -->

Cài package qua Package Manager hoặc Git URL. Unity phân giải các dependency UPM đã khai báo. Odin là dependency từ Asset Store và cần được cài trước; nếu thiếu, assembly Requirements của package sẽ báo dependency còn thiếu.

## Bắt đầu nhanh

Thêm component dưới đây, cấu hình target, member và modifier của transition trong Inspector, rồi gọi `SetProgress` với giá trị từ 0 đến 1. Phương thức này chuyển tiến độ cho `Apply(progress)`:

```csharp
using RiseOn.Transition;
using UnityEngine;

public sealed class PanelTransition : MonoBehaviour {
    [SerializeField] private Transition transition = new();

    public void SetProgress(float progress) => transition.Apply(progress);
}
```

Dùng các picker của package trong Inspector để chọn asset, target, type và member.

## Thành phần

- [Runtime](Runtime/README.md): source, target, branch, node, modifier, giá trị nghỉ và vòng đời lượt chạy.
- [Sources](Runtime/Sources/README.md), [Values](Runtime/Values/README.md), [Operations](Runtime/Operations/README.md) và [Modifiers](Runtime/Modifiers/README.md): hợp đồng của giá trị và phép toán.
- [Editor](Editor/README.md): drawer, kiểm tra cấu hình, sửa tham chiếu và picker của package.
- `TransitionSingle` và `TransitionPriorityList`: một transition, hoặc các quy tắc asset và inline có thứ tự.

Các field assigned và supplied giữ cả source Asset lẫn Custom. Picker type của package yêu cầu xác nhận mất dữ liệu trước khi ghi và dùng chung một thao tác xác nhận. Menu Odin chuẩn và Undo vẫn hoạt động như thường. Inspector, Check transition uses và bước kiểm tra build báo các chỗ sử dụng bị hỏng; Fix target ánh xạ đúng đối tượng tương ứng trong từng owner hoặc mở picker.

## Runtime và linking

Build preservation và Find uses kiểm tra mọi source được lưu, kể cả branch không hoạt động mà runtime có thể chọn về sau. Kiểm tra cấu hình hiển thị cho người dùng chỉ xét phần đang hoạt động. Journal và descriptor của nội dung Addressables được kiểm tra tính toàn vẹn trên toàn bộ bản ghi; bản ghi bị từ chối được dựng lại qua luồng xử lý owner thông thường.

Nội dung được build sau Player không được Player đó bảo toàn, giống `link.xml` của chính Addressables. Các member cần cho nội dung được build về sau phải được bảo toàn bằng cách build lại Player sau lần build nội dung đó. Không có cảnh báo cho trường hợp này.

## Lịch sử thay đổi

Xem [CHANGELOG.md](CHANGELOG.md).

### Chuyển đổi phiên bản

Phiên bản 2.0.0 thay đổi định danh package, namespace và assembly. Đọc hướng dẫn đổi tên gây mất tương thích và dữ liệu đã lưu trong [CHANGELOG.md](CHANGELOG.md) trước khi thay package cũ. Sao lưu asset và dữ liệu lưu của project sử dụng package; không có alias tương thích hay cơ chế tự động chuyển đổi type đã serialize.

## Phát triển

Chạy các bước kiểm tra package theo [CONTRIBUTING.md](https://github.com/riseongamestudio/Transition/blob/v2.0.0/CONTRIBUTING.md). Code sản phẩm dùng API picker đã khai báo của Core 8.0.21. Helper SinglePickerPanel của test dùng reflection vào phần dựng nội dung nội bộ của Core; ABI riêng của test này không phải API mở rộng được hỗ trợ. Đọc [Tests/README.md](Tests/README.md) để thiết lập test và đáp ứng yêu cầu chạy GUI.

## Giấy phép

Xem [LICENSE.md](LICENSE.md).
