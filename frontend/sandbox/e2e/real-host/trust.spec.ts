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

/** 安装期信任确认：Strict 策略下拒绝未受信作者包，批准重试后安装成功 */

/** 签名包路径，没配置时返回 null */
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

    // Strict 策略下首次上传返回 409，浏览器会记一条资源加载 error
    // 这个 409 是预期结果，单独放行，其余诊断照旧判失败
    diagnostics.allowResourceFailure(/\/plugins(?:\?|$)/);

    // 记录基线，结束后撤销本次批准的受信作者
    const baselineAuthors = new Set(await getTrustedAuthorFingerprints(request, session));
    await deletePlugin(request, session, testPluginId);
    await expect
      .poll(async () => (await getPluginDetail(request, session, testPluginId)) === null, { timeout: 30_000 })
      .toBe(true);

    try {
      await openConsole(page, session, 'zh-CN/plugins/?view=install');
      await expect(page.getByRole('heading', { name: '安装插件' })).toBeVisible();
      await page.locator('input[type=file]').setInputFiles(trustFpkg);
      // 已签名包，保持不勾选“允许未签名包”，走真实作者信任路径
      await page.getByRole('button', { name: '开始安装' }).click();

      // 信任拒绝后任务托盘出现“作者不受信”和一次性批准入口
      await expect(page.getByText('作者不受信').first()).toBeVisible({ timeout: 45_000 });
      const approveButton = page.getByRole('button', { name: '批准并重试' }).first();
      await expect(approveButton).toBeVisible();
      await approveButton.click();

      // 批准后自动重试，插件出现在真实宿主里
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

      // 宿主真的写入了运行时受信作者
      const approved = (await getTrustedAuthorFingerprints(request, session)).filter(
        (fingerprint) => !baselineAuthors.has(fingerprint)
      );
      expect(approved.length, '批准后宿主受信作者清单应新增本次作者指纹').toBeGreaterThan(0);
    } finally {
      // 还原宿主状态：卸载插件、撤销本次批准的受信作者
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
