# Coin 资源提交流程

以单个文件内容的精确字节数为准。文件大于 **104857600 字节**（100 MiB）时使用 Git LFS。文件等于或小于该值时使用普通 Git。模型、贴图、音频和其他文件适用同一规则。

## 本地制作与提交

在仓库根目录用以下命令查看文件的字节数。将示例路径替换为本次资源的仓库相对路径。

```bash
asset='Assets/Example/Large Model.fbx'
wc -c < "$asset"
```

- 大于阈值时，先运行 `git lfs install`（首次使用），再运行 `git lfs track --filename -- "$asset"`。检查 `.gitattributes` 中的规则只匹配此路径。根目录的文件在规则中用前导 `/` 将匹配限定在根目录。和资源一起暂存 `.gitattributes`。
- 等于或小于阈值时，直接用 `git add -- "$asset"`。若原来走 LFS，先确认手边是完整资源而非指针，再从 `.gitattributes` 移除此路径的 LFS 规则，用 `git add --renormalize -- "$asset"` 重新暂存，并暂存 `.gitattributes`。
- 资源改名时同步移动其路径规则，删除资源时删除对应规则。保留同目录其他路径的规则及 Unity YAML 合并属性。

本地制作人员和 agent 都在提交前运行同一检查。需要 Git 2.43 或更新版本以及 Python 3.9 或更新版本，校验 LFS 指针时需要 Git LFS。脚本只使用 Python 标准库。

```bash
uv run --no-project python Tools/check_lfs_policy.py --staged
```

暂存检查读取 Git 对象和暂存的属性。遇到 LFS 指针时会核对本地对象的实际字节数、SHA-256 与指针声明。对象不在本地时，先通过 Git LFS 取回对应版本后再检查。修正报错路径并重新暂存，直到检查通过。

## 推送和工单通知

从目标远端刷新引用，使用固定的待推送提交 SHA 运行检查。首次推送分支时排除实际 PR 目标分支已包含的提交。更新已存在的远端分支时，再用另一个 `--exclude` 排除该分支当前远端提交。检查逐个读取即将推送的提交，覆盖后续提交已删除或替换的资源版本。

```bash
git fetch origin
tip=$(git rev-parse HEAD)
uv run --no-project python Tools/check_lfs_policy.py --push "$tip" --exclude origin/main
```

每条 `LFS` 输出列出新增或更新的路径、实际字节数及内容 SHA-256。推送前如有这类输出，在对应 Multica 工单用有效成员提及通知 [@shop iii](mention://member/f91fa471-fa5c-4ca5-a8da-90ce83320385)。在工单编辑器中选中该成员，或用上面链接的 Markdown 成员提及语法发布。通知列出每个路径的实际字节数、采用该资源版本的原因、SHA-256 及新增 LFS 存储影响。

以不同 SHA-256 分别估算新增对象的字节数。同一 SHA-256 被多个路径引用时合计一次。已确认存在于本仓库远端 LFS 的对象可写为预计复用。远端是否已有该对象未知时，注明按完整对象字节数估算。发出通知后按项目既有可整合和可 PR 流程继续，通知本身无需等待回复。推送检查后如更换提交，按新 SHA 复查并通知变化。
