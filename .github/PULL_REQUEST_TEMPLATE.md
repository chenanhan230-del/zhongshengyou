## 改动内容 / What changed

<!-- 一句话说明这个 PR 做了什么 -->

## 提交前自检 / Pre-flight checklist

- [ ] 不含游戏本体、官方二进制（主程序集 / 安装包 / 原生库）、美术音频与配置表资源
- [ ] 不含任何在线身份校验、安全检测、联网鉴权的规避代码 —— 这类内容**不进入本仓库任何分支**，包括本 PR
- [ ] 不含真实密钥（`sk-` / `ghp_` / `github_pat_`）与本机绝对路径
- [ ] 单文件小于 2 MB；`.dll` 只出现在 `dist/`
- [ ] 新增或修改了发布文件时，已同步更新 `SHA256SUMS.txt`
- [ ] 本地跑过 `sha256sum -c SHA256SUMS.txt`

## 关联 Issue / Related issue

Closes #
