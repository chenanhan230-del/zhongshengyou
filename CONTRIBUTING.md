# 贡献指南 / Contributing

## 分支纪律 / Branch discipline

- `main` 只承载可公开发布的原创文件：MOD 源码、编译产物、加载脚本、文档与校验清单。维护者直接推送，外部贡献一律走 Pull Request。
- 外部贡献请新建 `contrib/<领域>-<短描述>` 分支后提交 PR，例如 `contrib/ui-save-slots`。
- 任何与在线身份校验、安全检测、联网鉴权相关的实验代码、补丁或工具，**不进入本仓库的任何分支**。这类代码会改变项目性质，使整个仓库从"原创玩法扩展"变成"在线校验规避材料"，直接触发平台滥用举报与下架，并让校验清单失去意义。需要讨论这类话题请写在 Issue 文字里，不要提交代码。

## 自动门禁 / Automated gate

每次 push 与 PR 都会运行 `.github/workflows/repo-guard.yml`：

1. 受限模式扫描（密钥前缀、本机绝对路径、鉴权规避关键词、受限目录名）；
2. 体积门禁：单文件不得超过 2 MB，游戏本体级二进制一律进不来；
3. 类型门禁：`.apk` / `.obb` / `.ab` / `.so` / `.sav` / `.log` 拒收；`.dll` 只允许放在 `dist/`；
4. `sha256sum -c SHA256SUMS.txt` 必须通过。

任何一条失败即红，无法合入。要新增发布文件，请同时更新 `SHA256SUMS.txt`。

## 提交信息 / Commit messages

```
<type>: <一句话>
```
`type` 取 `feat` / `fix` / `perf` / `docs` / `build` / `chore`。同一提交只做一件事。

## 许可 / License

提交即视为同意以 MIT 协议授权（见 [LICENSE](LICENSE)）。
