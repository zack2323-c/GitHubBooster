# 自签 CA 与代码签名

一套本地 PKI，用来给 `GitHubBooster.exe` 做 Authenticode 签名。

**先说清楚它能做什么、不能做什么**——避免误用。

---

## 它能做到

- 资源管理器里 exe 属性页出现「数字签名」标签，签署者显示 `GitHub Booster Project`
- 目标机器导入根证书后，签名状态变成 **有效**（不再是"未知发布者"）
- 企业内网批量分发时，可以统一预置根证书，全部内网程序互相信任
- 每次构建自动签名，不再依赖 Windows SDK 的 signtool

## 它做不到

| 期望 | 实际 |
|---|---|
| 让 SmartScreen 不弹 | ❌ SmartScreen 走云端信誉，不查本地根证书 |
| 让陌生用户直接信任 | ❌ 用户仍要手动导入根证书，比点一次"仍要运行"更麻烦 |
| 替代正式代码签名证书 | ❌ 正式分发请买 OV/EV 证书（见 `docs/SIGNING.md`） |
| 对杀毒软件生效 | ⚠️ 部分杀软见到"证书链不完整"反而更警惕 |

**结论**：这是一套**自用 / 内网 / 开发验证**的签名设施，不是对外分发的替代品。

---

## 目录

```
pki/
├─ make-ca.sh          生成根 CA + 代码签名证书（OpenSSL）
├─ sign.ps1            给 exe 签名（PowerShell 内置，无需 signtool）
├─ install-root.ps1    安装根证书到「受信任的根证书颁发机构」（需管理员）
├─ uninstall-root.ps1  卸载
└─ out/                生成物（已 gitignore）
   ├─ root-ca.key      ★ 根私钥，绝密
   ├─ root-ca.crt      根证书，可分发
   ├─ codesign.key     签名私钥
   ├─ codesign.crt     签名证书
   └─ codesign.pfx     打包证书（密码 booster-sign）
```

---

## 使用

### 1. 生成（只做一次）

```bash
cd pki
bash make-ca.sh
```

> Git Bash 下如果报 `subject name is expected to be in the format...`，
> 是路径转换把 `/C=CN/...` 当成了路径。加上：
> ```bash
> MSYS_NO_PATHCONV=1 MSYS2_ARG_CONV_EXCL='*' bash make-ca.sh
> ```

生成后 **立刻备份 `out/root-ca.key`**。这个文件丢了，以后就再也签不出让老用户信任的程序；泄露了，任何人都能冒充你。

### 2. 签名

```powershell
cd pki
powershell -File sign.ps1
```

脚本会：从 pfx 导入证书到 `CurrentUser\My` → 给 `发布产物\GitHubBooster.exe` 签名 → 打印校验结果。

### 3. 让本机信任（可选）

```powershell
# 以管理员身份运行
powershell -File install-root.ps1
```

装完后 `Get-AuthenticodeSignature` 的状态会从 `UnknownError` 变成 `Valid`。

---

## 证书参数

| 项 | 根 CA | 代码签名 |
|---|---|---|
| 算法 | RSA 4096 | RSA 3072 |
| 有效期 | 10 年 | 3 年 |
| 用途 | `keyCertSign, cRLSign` | `codeSigning` |
| 主体 | `C=CN, O=GitHub Booster Project, CN=GitHub Booster Root CA` | `...CN=GitHub Booster Code Signing` |
| 扩展 | `CA:TRUE, pathlen:0` | `CA:FALSE` |

---

## 已接入构建

`build.ps1` 末尾会自动调用签名（证书存在时），所以：

```
build.ps1  →  编译 + 签名
pack.ps1   →  打包（内含签名过的 exe）+ 归档
```

**注意顺序**：签名必须发生在打包之前，否则 zip 里会是未签名的 exe。

---

## 安全要求

1. `out/root-ca.key`、`out/codesign.key` **不要进版本库**（`.gitignore` 已排除 `pki/out/`）；
2. 根私钥建议离线保存（U 盘 / 加密压缩包），构建机只放代码签名私钥；
3. 别人拿到根私钥 = 能签出任何被你的用户信任的程序；
4. 证书过期前（3 年）需要重新签发代码签名证书，根证书不用动。
