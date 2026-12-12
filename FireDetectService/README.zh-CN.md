# FireDetectService

FireDetectService 是一个基于 ASP.NET Core 8（.NET 8）的 Web API 服务，提供**火焰/烟雾检测**能力。它使用基于 Ultralytics YOLO11s 微调的火焰/烟雾检测模型（[`leeyunjai/yolo11-firedetect`](https://huggingface.co/leeyunjai/yolo11-firedetect)、[`pyronear/yolov11s`](https://huggingface.co/pyronear/yolov11s)），并通过简单的 HTTP 端点接收图片（文件或 base64 字符串）并返回检测结果。

## 功能特性

- **火焰/烟雾检测**：`leeyunjai/yolo11-firedetect` 模型。
- **两个检测端点**：
  - `POST /api/detect/fire` — 以 JSON 返回检测结果（可选附带标注图片）。
  - `POST /api/detect/fireimg` — 以 PNG 图片流返回标注后的图片。
- **风险等级评估**：每个结果包含 `HasSmokeOrFire`、风险等级（`none` / `low` / `medium` / `high`）以及最高置信度。
- **灵活的输入方式**：支持 multipart `file` 上传或 `base64` 编码的图片字符串。
- **CPU 与 CUDA（NVIDIA GPU）执行提供程序**：通过 `YoloDotNet.ExecutionProvider` 支持。
- **启动时模型预热**：避免首个请求的冷启动延迟。
- **Swagger UI**：在 Development 环境下可用。
- **内置演示页面**（`wwwroot/index.html`），便于快速测试。

## 快速开始

### 环境要求

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- 可选：支持 CUDA 的 NVIDIA GPU，以使用 CUDA 执行提供程序。

### 构建

```powershell
dotnet build
```

### 运行

```powershell
dotnet run --project FireDetectService
```

服务监听默认的 ASP.NET Core 地址。在 Development 环境下，可通过 `https://localhost:{port}/swagger`（或对应的 HTTP 地址）打开 Swagger UI，演示页面由根路径（`/`）提供。

## API 说明

路由基址：`/api/detect`

### 1. `POST /api/detect/fire`

以 JSON 返回检测结果。

**请求**（`multipart/form-data`）：

| 参数      | 类型   | 是否必填 | 说明                                                                 |
|-----------|--------|----------|----------------------------------------------------------------------|
| `file`    | file   | 否       | 待分析的图片。`file` 与 `base64` 至少提供其一。                      |
| `base64`  | string | 否       | base64 编码的图片字符串。两者同时提供时优先处理。                    |
| `withimg` | bool   | 否       | 为 `true` 时，响应中的 `value.Image` 字段附带标注图片。               |

**响应**（JSON）：

```jsonc
{
  "code": 200,     // 状态码，成功为 200
  "msg": "success",
  "value": {
    "hasSmokeOrFire": true,
    "riskLevel": "high",        // none / low / medium / high
    "maxConfidence": 0.93,
    "items": [
      {
        "label": "火",           // 中文标签，如 "火"、"烟"
        "confidence": 0.93,
        "left": 120,
        "top": 80,
        "right": 300,
        "bottom": 260,
        "width": 180,
        "height": 180
      }
    ],
    "image": "<base64 PNG，仅当 withimg=true 时存在>"
  }
}
```

### 2. `POST /api/detect/fireimg`

以 PNG 图片流返回标注后的图片。

**请求**（`multipart/form-data`）：

| 参数      | 类型   | 是否必填 | 说明                                           |
|-----------|--------|----------|------------------------------------------------|
| `file`    | file   | 否       | 待分析的图片。`file` 与 `base64` 至少提供其一。|
| `base64`  | string | 否       | base64 编码的图片字符串。两者同时提供时优先处理。|

**响应**：`image/png` 二进制流，图片上已绘制检测框。

### 响应数据结构

**`DetectionResult`**

| 字段            | 类型              | 说明                                          |
|-----------------|-------------------|-----------------------------------------------|
| `hasSmokeOrFire`| `bool`            | 是否检测到火焰/烟雾。                         |
| `riskLevel`     | `string`          | `none` / `low` / `medium` / `high`。          |
| `maxConfidence` | `double`          | 结果中的最高检测置信度。                      |
| `items`         | `DetectionItem[]` | 检测到的目标列表。                            |
| `image`         | `byte[]?`         | 标注图片，仅当 `withimg=true` 时填充。        |

**`DetectionItem`**

| 字段         | 类型     | 说明                                        |
|--------------|----------|---------------------------------------------|
| `label`      | `string` | 中文标签，如 `"火"`、`"烟"`。               |
| `confidence` | `double` | 检测置信度（0–1）。                         |
| `left`       | `int`    | 检测框左坐标。                              |
| `top`        | `int`    | 检测框上坐标。                              |
| `right`      | `int`    | 检测框右坐标。                              |
| `bottom`     | `int`    | 检测框下坐标。                              |
| `width`      | `int`    | 检测框宽度。                                |
| `height`     | `int`    | 检测框高度。                                |

**`QueryResult<T>`**

| 字段    | 类型     | 说明                  |
|---------|----------|-----------------------|
| `code`  | `int`    | 状态码（成功为 `200`）。|
| `msg`   | `string` | 状态信息。            |
| `value` | `T`      | 载荷数据。            |

## 模型信息

- **模型文件**：`models/leeyunjai/firedetect-11s.onnx`（默认）、`models/pyronear/best.onnx`
- **ONNX 导出**：面向 CPU 推理。
- **训练数据**：`pyronear/pyro-dataset`。
- **检测标签**：火焰相关键（`fire` / `火` / `flame`）映射为 `"火"`，烟雾相关键（`smoke` / `烟`）映射为 `"烟"`，复合键（`fire_smoke` / `smoke_fire` / `烟火`）映射为 `"烟火"`。同时映射了 COCO 80 类别的中文名。碎片检测框通过重叠（IOI）阈值 0.3 进行合并。

## 配置说明

配置从 `appsettings.json` 读取：

```json
{
  "Yolo": {
    "ModelPath": "models/leeyunjai/firedetect-11s.onnx",
    "Confidence": 0.25,
    "IoU": 0.45,
    "LetterboxSize": 640,
    "Provider": "CPU"
  }
}
```

| 键             | 说明                                            |
|----------------|-------------------------------------------------|
| `ModelPath`    | ONNX 模型文件路径。                             |
| `Confidence`   | 检测置信度阈值。                                |
| `IoU`          | NMS 的交并比阈值。                              |
| `LetterboxSize`| Letterbox 输入尺寸。                            |
| `Provider`     | 执行提供程序：`CPU` 或 `CUDA`（NVIDIA GPU）。   |

其他行为：

- 上传大小限制为 20 MB。
- `YoloWarmUpHostedService` 在启动时执行预热推理，使模型在首个请求前完成加载。

## 引用的开源项目

| 依赖                                      | 版本          | 用途                    | 许可证   |
|-------------------------------------------|---------------|-------------------------|----------|
| YoloDotNet                                | 4.2.0         | ONNX 推理（YOLO）       | MIT      |
| YoloDotNet.ExecutionProvider.Cpu          | 1.1.0         | CPU 执行提供程序        | —        |
| YoloDotNet.ExecutionProvider.Cuda         | 1.1.0         | CUDA 执行提供程序       | —        |
| Swashbuckle.AspNetCore                    | 6.5.0         | Swagger API 文档        | MIT      |
| SkiaSharp                                 | （传递依赖）  | 图片解码 / 绘制标注     | BSD/MIT  |
| leeyunjai/yolo11-firedetect（模型）       | —             | 火焰/烟雾检测模型       | AGPL-3.0 |
| pyronear/yolov11s（模型）       | —             | 火焰/烟雾检测模型       | AGPL-3.0 |


## 许可证

本项目采用 **GNU Affero 通用公共许可证 v3.0（AGPL-3.0）** 分发。

本项目的火焰/烟雾检测模型基于 Ultralytics YOLO11s 微调。由于该模型是在 Ultralytics YOLO11（AGPL-3.0）预训练权重基础上微调的衍生作品，因此沿用 AGPL-3.0 分发。若您在产品或服务中使用这些权重，需遵守 AGPL-3.0 义务，除非持有 Ultralytics 企业许可。请以随附的 `License.md` 与 `models/yolov11s/LICENSE` 文件为准了解最终许可条款。
