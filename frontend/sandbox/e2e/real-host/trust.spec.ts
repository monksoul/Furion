import {
  apiBase,
  authHeaders,
  deletePlugin,
  expect,
  getPluginDetail,
  getPlugins,
  getTrustedAuthorFingerprints,
  openConsole,
  test,
  testPluginId
} from './fixtures';

/**
 * 安装期信任确认专项（Strict 信任策略 + 未受信作者签名包）
 *
 * 默认示例宿主以 Development 的 `PackageTrustPolicy: Warn` 运行，未签名包直接放行，
 * 走不到安装期的“作者不受信 → 批准并重试”分支。本 spec 只在显式准备的环境里执行：
 *
 * 1) 生成签名私钥并打一个未受信作者的包：
 *      node -e "const{generateKeyPairSync}=require('node:crypto');const fs=require('node:fs');const{privateKey}=generateKeyPairSync('rsa',{modulusLength:2048});fs.writeFileSync(process.argv[1],privateKey.export({type:'pkcs8',format:'pem'}))" e2e-key.pem
 *      dotnet backend/tools/Furion.Tool/bin/Debug/net11.0/Furion.Tool.dll pack \
 *        -s backend/samples/Furion.Samples.StaticFrontend -o signed.fpkg -k e2e-key.pem --signer "E2E <e2e@example.com>"
 * 2) 以 Strict 信任策略启动宿主（隔离数据目录），并指向签名包：
 *      FURION_TRUST_POLICY=Strict FURION_TRUST_FPKG=<signed.fpkg> FURION_HOST_PORT=5122 \
 *        node scripts/real-host-start.mjs
 * 3) 跑本用例：
 *      FURION_TRUST_POLICY=Strict FURION_TRUST_FPKG=<signed.fpkg> FURION_HOST_PORT=5122 \
 *        pnpm exec playwright test -c playwright.real-host.config.ts e2e/real-host/trust.spec.ts
 *
 * 条件不满足时整组跳过并说明原因，不伪造通过。
 */

/** 签名包路径；未提供时返回 null。 */
function resolveTrustFpkg(): string | null {
  const explicit = process.env.FURION_TRUST_FPKG;
  if (explicit === undefined || explicit.length === 0) return null;
  return explicit;
}

const trustFpkg = resolveTrustFpkg();
const trustPolicy = process.env.FURION_TRUST_POLICY ?? null;

const SKIP_REASON =
  '安装期信任确认需要显式准备的环境：FURION_TRUST_POLICY=Strict + FURION_TRUST_FPKG 指向未受信作者签名包；' +
  '当前 trustPolicy=' + String(trustPolicy) + '，trustFpkg=' + String(trustFpkg) +
  '。准备步骤见 e2e/real-host/trust.spec.ts 顶部注释或 .frontend-refactor/research/real-host-e2e.md';

test.describe('安装期信任确认（Strict）', () => {
  test.skip(trustPolicy !== 'Strict' || trustFpkg === null, SKIP_REASON);

  test('未受信作者包先被宿主拒绝，批准并重试后安装成功', async ({ page, request, session, diagnostics }) => {
    if (trustFpkg === null) return;

    // 第一次上传会被宿主按 Strict 策略以 409 拒绝；浏览器会把该 XHR 记成一条资源加载 error。
    // 这是本用例要验证的预期拒绝，显式放行该 409，其余诊断仍照旧失败。
    diagnostics.allowResourceFailure(/\/plugins(?:\?|$)/);

    // 记录基线，结束后撤销本次运行时批准的受信作者。
    const baselineAuthors = new Set(await getTrustedAuthorFingerprints(request, session));
    await deletePlugin(request, session, testPluginId);
    await expect
      .poll(async () => (await getPluginDetail(request, session, testPluginId)) === null, { timeout: 30_000 })
      .toBe(true);

    try {
      await openConsole(page, session, 'zh-CN/plugins/?view=install');
      await expect(page.getByRole('heading', { name: '安装插件' })).toBeVisible();
      await page.locator('input[type=file]').setInputFiles(trustFpkg);
      // 已签名包：勾选“允许未签名包”也会被宿主按签名判定，保持不勾选以走真实作者信任路径。
      await page.getByRole('button', { name: '开始安装' }).click();

      // 宿主返回信任拒绝后，任务托盘展示“作者不受信”与一次性批准入口。
      await expect(page.getByText('作者不受信').first()).toBeVisible({ timeout: 45_000 });
      const approveButton = page.getByRole('button', { name: '批准并重试' }).first();
      await expect(approveButton).toBeVisible();
      await approveButton.click();

      // 批准后自动重试同一安装，插件应出现在真实宿主里。
      await expect
        .poll(
          async () => (await getPlugins(request, session)).some((plugin) => plugin.pluginId === testPluginId),
          { timeout: 90_000, message: '批准并重试后插件未安装成功' }
        )
        .toBe(true);
      await expect
        .poll(async () => (await getPluginDetail(request, session, testPluginId))?.identity?.state ?? null, {
          timeout: 60_000
        })
        .toBe('enabled');

      // 宿主确实记录了运行时受信作者（批准是真实写入，不是前端假动作）。
      const approved = (await getTrustedAuthorFingerprints(request, session)).filter(
        (fingerprint) => !baselineAuthors.has(fingerprint)
      );
      expect(approved.length, '批准后宿主受信作者清单应新增本次作者指纹').toBeGreaterThan(0);
    } finally {
      // 还原真实宿主状态：卸载测试插件、撤销本次运行时批准的受信作者。
      await deletePlugin(request, session, testPluginId);
      const after = await getTrustedAuthorFingerprints(request, session);
      for (const fingerprint of after) {
        if (baselineAuthors.has(fingerprint)) continue;
        const response = await request.delete(
          apiBase + '/plugins/trusted-authors/' + encodeURIComponent(fingerprint),
          { headers: authHeaders(session) }
        );
        if (!response.ok() && response.status() !== 404) {
          throw new Error('撤销测试受信作者失败：HTTP ' + response.status() + ' ' + (await response.text()).slice(0, 200));
        }
      }
    }
  });
});
