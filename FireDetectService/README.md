# FireDetectService

FireDetectService is a web API service built on ASP.NET Core 8 (.NET 8) that provides **fire and smoke detection** capabilities. It uses a fire/smoke detection model fine-tuned from Ultralytics YOLO11s ([`leeyunjai/yolo11-firedetect`](https://huggingface.co/leeyunjai/yolo11-firedetect)、[`pyronear/yolov11s`](https://huggingface.co/pyronear/yolov11s)) and exposes simple HTTP endpoints to upload an image (as a file or base64-encoded string) and obtain detection results.

## Features

- **Fire / smoke detection** powered by `leeyunjai/yolo11-firedetect`.
- **Two detection endpoints**:
  - `POST /api/detect/fire` — returns detection results as JSON (optionally includes the annotated image).
  - `POST /api/detect/fireimg` — returns the annotated image as a PNG stream.
- **Risk level assessment** — each result includes `HasSmokeOrFire`, a risk level (`none` / `low` / `medium` / `high`), and the maximum confidence.
- **Flexible input** — accept either multipart `file` upload or a `base64`-encoded image string.
- **CPU and CUDA (NVIDIA GPU) execution providers** via `YoloDotNet.ExecutionProvider`.
- **Model warm-up** on startup to avoid cold-start latency on the first request.
- **Swagger UI** available in the Development environment.
- **Built-in demo page** (`wwwroot/index.html`) for quick testing.

## Quick Start

### Requirements

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Optional: an NVIDIA GPU with CUDA support to use the CUDA execution provider.

### Build

```powershell
dotnet build
```

### Run

```powershell
dotnet run --project FireDetectService
```

The service listens on the default ASP.NET Core URL. In the Development environment, open the Swagger UI at `https://localhost:{port}/swagger` (or the HTTP equivalent), and the demo page is served at the root (`/`).

## API Reference

Base route: `/api/detect`

### 1. `POST /api/detect/fire`

Returns detection results as JSON.

**Request** (`multipart/form-data`):

| Parameter | Type   | Required | Description                                                                 |
|-----------|--------|----------|-----------------------------------------------------------------------------|
| `file`    | file   | No       | Image to analyze. One of `file` or `base64` must be provided.               |
| `base64`  | string | No       | Base64-encoded image string. Treated with priority when both are provided.  |
| `withimg` | bool   | No       | When `true`, the response includes the annotated image in the `value.Image` field. |

**Response** (JSON):

```jsonc
{
  "code": 200,     // status code, 200 on success
  "msg": "success",
  "value": {
    "hasSmokeOrFire": true,
    "riskLevel": "high",        // none / low / medium / high
    "maxConfidence": 0.93,
    "items": [
      {
        "label": "火",           // Chinese label, e.g. "火" (fire) or "烟" (smoke)
        "confidence": 0.93,
        "left": 120,
        "top": 80,
        "right": 300,
        "bottom": 260,
        "width": 180,
        "height": 180
      }
    ],
    "image": "<base64 PNG, only when withimg=true>"
  }
}
```

### 2. `POST /api/detect/fireimg`

Returns the annotated image as a PNG stream.

**Request** (`multipart/form-data`):

| Parameter | Type   | Required | Description                                                       |
|-----------|--------|----------|-------------------------------------------------------------------|
| `file`    | file   | No       | Image to analyze. One of `file` or `base64` must be provided.     |
| `base64`  | string | No       | Base64-encoded image string. Treated with priority.               |

**Response**: `image/png` binary stream with detection bounding boxes drawn on the image.

### Response Data Structures

**`DetectionResult`**

| Field           | Type             | Description                                                        |
|-----------------|------------------|--------------------------------------------------------------------|
| `hasSmokeOrFire`| `bool`           | Whether any fire/smoke was detected.                               |
| `riskLevel`     | `string`         | `none` / `low` / `medium` / `high`.                                |
| `maxConfidence` | `double`         | Highest detection confidence in the result.                        |
| `items`         | `DetectionItem[]`| List of detected objects.                                          |
| `image`         | `byte[]?`        | Annotated image, populated only when `withimg=true`.               |

**`DetectionItem`**

| Field        | Type     | Description                                         |
|--------------|----------|-----------------------------------------------------|
| `label`      | `string` | Chinese label, e.g. `"火"` (fire), `"烟"` (smoke).   |
| `confidence` | `double` | Detection confidence (0–1).                         |
| `left`       | `int`    | Bounding-box left coordinate.                       |
| `top`        | `int`    | Bounding-box top coordinate.                        |
| `right`      | `int`    | Bounding-box right coordinate.                      |
| `bottom`     | `int`    | Bounding-box bottom coordinate.                     |
| `width`      | `int`    | Bounding-box width.                                 |
| `height`     | `int`    | Bounding-box height.                                |

**`QueryResult<T>`**

| Field   | Type     | Description                     |
|---------|----------|---------------------------------|
| `code`  | `int`    | Status code (`200` on success). |
| `msg`   | `string` | Status message.                 |
| `value` | `T`      | Payload.                        |

## Model Information

- **Model files**: `models/yolov11s/firedetect-11s.onnx` (default), `models/pyronear/best.onnx`
- **ONNX export** for CPU inference.
- **Detection labels**: fire-related keys (`fire` / `火` / `flame`) map to `"火"`, smoke-related keys (`smoke` / `烟`) map to `"烟"`, and combined keys (`fire_smoke` / `smoke_fire` / `烟火`) map to `"烟火"`. The COCO 80-class labels are also mapped to their Chinese names. Fragmented boxes are merged using an overlap (IOI) threshold of 0.3.

## Configuration

Configuration is read from `appsettings.json`:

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

| Key            | Description                                              |
|----------------|----------------------------------------------------------|
| `ModelPath`    | Path to the ONNX model file.                             |
| `Confidence`   | Detection confidence threshold.                          |
| `IoU`          | Intersection-over-Union threshold for NMS.               |
| `LetterboxSize`| Letterbox input size.                                    |
| `Provider`     | Execution provider: `CPU` or `CUDA` (NVIDIA GPU).        |

Other behaviors:

- Maximum upload size is limited to 20 MB.
- The `YoloWarmUpHostedService` performs a warm-up inference on startup so the model is loaded before the first request.

## Open Source Projects Used

| Dependency                              | Version | Purpose                      | License |
|-----------------------------------------|---------|------------------------------|---------|
| YoloDotNet                              | 4.2.0   | ONNX inference (YOLO)        | MIT     |
| YoloDotNet.ExecutionProvider.Cpu        | 1.1.0   | CPU execution provider       | —       |
| YoloDotNet.ExecutionProvider.Cuda       | 1.1.0   | CUDA execution provider      | —       |
| Swashbuckle.AspNetCore                  | 6.5.0   | Swagger API documentation    | MIT     |
| SkiaSharp                               | (transitive) | Image decoding / annotation | BSD/MIT |
| leeyunjai/yolo11-firedetect (model)     | —       | Fire/smoke detection model   | AGPL-3.0 |
| pyronear/yolov11s (model)     | —       | Fire/smoke detection model   | AGPL-3.0 |

## License

This project is distributed under the **GNU Affero General Public License v3.0 (AGPL-3.0)**.

The fire/smoke detection model is fine-tuned from Ultralytics YOLO11s. AGPL-3.0 was selected because the model is a derivative work fine-tuned from Ultralytics YOLO11 (AGPL-3.0) pretrained weights, and is therefore distributed under the same license. If you use these weights in a product or service, the AGPL-3.0 obligations apply unless you hold an Ultralytics Enterprise License. Please refer to the shipped `License.md` and `models/yolov11s/LICENSE` files for the authoritative licensing terms.
