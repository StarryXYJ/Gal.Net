# Live2D SDK 下载请求头

- 状态：confirmed。
- 现象：Cubism Native 5 R1 官方 ZIP 地址通过 PowerShell 下载成功，但 Python `urllib.request.urlopen` 默认请求收到 HTTP 403。
- 发现与验证：同一地址改用 `User-Agent: Mozilla/5.0` 返回 HTTP 200 和 `application/zip`；服务端内部判断依据未知。
- 做法：自动下载时显式提供 User-Agent，并对完整文件验证固定 SHA-256。不要将状态码 200 当作文件完整性验证。
- 范围：官方 Cubism Native SDK 下载，见 `scripts/ci/live2d_demo.py`。
