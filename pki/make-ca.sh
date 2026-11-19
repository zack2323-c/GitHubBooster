#!/usr/bin/env bash
# ---------------------------------------------------------------------------
#  生成自签 CA + 代码签名证书（OpenSSL）
#
#  产出（全部在 pki/out/ 下，已 gitignore）：
#    root-ca.key     根 CA 私钥   ★ 绝密，泄露等于任何人都能冒充你的签名
#    root-ca.crt     根 CA 证书   → 分发时给用户导入「受信任的根证书颁发机构」
#    codesign.key    签名私钥
#    codesign.crt    签名证书（带 codeSigning EKU）
#    codesign.pfx    打包后的证书（给 signtool / Set-AuthenticodeSignature 用）
#
#  用法：bash make-ca.sh [输出目录]
# ---------------------------------------------------------------------------
set -euo pipefail

OUT="${1:-$(cd "$(dirname "$0")" && pwd)/out}"
mkdir -p "$OUT"
cd "$OUT"

ORG="GitHub Booster Project"
CN_ROOT="GitHub Booster Root CA"
CN_CODE="GitHub Booster Code Signing"
PFX_PASS="booster-sign"

echo "==> 输出目录: $OUT"

if [ -f root-ca.key ]; then
    echo "!! root-ca.key 已存在。"
    echo "   根证书是不可再生资源：重新生成会让所有已导入旧根证书的机器失效。"
    echo "   确实要重建，请先备份并手动删除 out/ 目录。"
    exit 1
fi

# ---- 1. 根 CA --------------------------------------------------------------
echo "==> 生成根 CA（4096 位 RSA，有效期 10 年）"
openssl genrsa -out root-ca.key 4096 2>/dev/null
openssl req -x509 -new -nodes -key root-ca.key -sha256 -days 3650 \
    -subj "/C=CN/O=${ORG}/CN=${CN_ROOT}" \
    -addext "basicConstraints=critical,CA:TRUE,pathlen:0" \
    -addext "keyUsage=critical,keyCertSign,cRLSign" \
    -addext "subjectKeyIdentifier=hash" \
    -out root-ca.crt

# ---- 2. 代码签名私钥 + CSR -------------------------------------------------
echo "==> 生成代码签名私钥（3072 位 RSA，有效期 3 年）"
openssl genrsa -out codesign.key 3072 2>/dev/null
openssl req -new -key codesign.key \
    -subj "/C=CN/O=${ORG}/CN=${CN_CODE}" \
    -out codesign.csr

cat > codesign.ext <<'EXT'
basicConstraints=critical,CA:FALSE
keyUsage=critical,digitalSignature
extendedKeyUsage=critical,codeSigning
authorityKeyIdentifier=keyid,issuer
subjectKeyIdentifier=hash
EXT

echo "==> 用根 CA 签发代码签名证书"
openssl x509 -req -in codesign.csr -CA root-ca.crt -CAkey root-ca.key \
    -CAcreateserial -out codesign.crt -days 1095 -sha256 \
    -extfile codesign.ext 2>/dev/null

# ---- 3. 打包 PFX -----------------------------------------------------------
echo "==> 打包 codesign.pfx（密码：${PFX_PASS}）"
openssl pkcs12 -export -out codesign.pfx \
    -inkey codesign.key -in codesign.crt -certfile root-ca.crt \
    -passout "pass:${PFX_PASS}" \
    -name "GitHub Booster Code Signing"

rm -f codesign.csr codesign.ext root-ca.srl 2>/dev/null || true

# ---- 4. 自检 ---------------------------------------------------------------
echo ""
echo "==> 证书信息"
openssl x509 -in root-ca.crt -noout -subject -dates -fingerprint -sha256 | sed 's/^/    /'
echo ""
openssl x509 -in codesign.crt -noout -subject -dates -ext extendedKeyUsage | sed 's/^/    /'

echo ""
echo "==> 完成。文件清单："
ls -1 "$OUT"
echo ""
echo "⚠  root-ca.key 是整套体系的根，泄露 = 别人能签出被你的用户信任的任何程序。"
echo "   请离线备份，不要提交到仓库、不要发给别人。"
