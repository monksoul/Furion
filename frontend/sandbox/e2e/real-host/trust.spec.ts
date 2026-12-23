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
  testPluginId,
} from './fixtures';

function resolveTrustFpkg(): string | null {
  const explicit = process.env.FURION_TRUST_FPKG;
  if (explicit === undefined || explicit.length === 0) return null;
  return explicit;
}

const trustFpkg = resolveTrustFpkg();
const trustPolicy = process.env.FURION_TRUST_POLICY ?? null;

const SKIP_REASON =
  '安装期信任确认需要显式准备的环境：FURION_TRUST_POLICY=Strict + FURION_TRUST_FPKG 指向未受信作者签名包；' +
  '当前 trustPolicy=' +
  String(trustPolicy) +
  '，trustFpkg=' +
  String(trustFpkg) +
  '。准备步骤见 e2e/real-host/trust.spec.ts 顶部注释或 .frontend-refactor/research/real-host-e2e.md';

test.describe('安装期信任确认（Strict）', () => {
  test.skip(trustPolicy !== 'Strict' || trustFpkg === null, SKIP_REASON);

  test('未受信作者包先被宿主拒绝，批准并重试后安装成功', async ({ page, request, session, diagnostics }) => {
    if (trustFpkg === null) return;

    diagnostics.allowResourceFailure(/\/plugins(?:\?|$)/);

    const baselineAuthors = new Set(await getTrustedAuthorFingerprints(request, session));
    await deletePlugin(request, session, testPluginId);
    await expect
      .poll(async () => (await getPluginDetail(request, session, testPluginId)) === null, { timeout: 30_000 })
      .toBe(true);

    try {
      await openConsole(page, session, 'zh-CN/plugins/?view=install');
      await expect(page.getByRole('heading', { name: '安装插件' })).toBeVisible();
      await page.locator('input[type=file]').setInputFiles(trustFpkg);
      await page.getByRole('button', { name: '开始安装' }).click();

      await expect(page.getByText('作者不受信').first()).toBeVisible({ timeout: 45_000 });
      const approveButton = page.getByRole('button', { name: '信任作者并重试' }).first();
      await expect(approveButton).toBeVisible();
      await approveButton.click();

      await expect
        .poll(async () => (await getPlugins(request, session)).some((plugin) => plugin.pluginId === testPluginId), {
          timeout: 90_000,
          message: '批准并重试后插件未安装成功',
        })
        .toBe(true);
      await expect
        .poll(async () => (await getPluginDetail(request, session, testPluginId))?.identity?.state ?? null, {
          timeout: 60_000,
        })
        .toBe('enabled');

      const approved = (await getTrustedAuthorFingerprints(request, session)).filter(
        (fingerprint) => !baselineAuthors.has(fingerprint),
      );
      expect(approved.length, '批准后宿主受信作者清单应新增本次作者指纹').toBeGreaterThan(0);
    } finally {
      await deletePlugin(request, session, testPluginId);
      const after = await getTrustedAuthorFingerprints(request, session);
      for (const fingerprint of after) {
        if (baselineAuthors.has(fingerprint)) continue;
        const response = await request.delete(apiBase + '/plugins/trusted-authors/' + encodeURIComponent(fingerprint), {
          headers: authHeaders(session),
        });
        if (!response.ok() && response.status() !== 404) {
          throw new Error(
            '撤销测试受信作者失败：HTTP ' + response.status() + ' ' + (await response.text()).slice(0, 200),
          );
        }
      }
    }
  });
});
