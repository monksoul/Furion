import {
  apiBase,
  CONFIG_TEST_KEY,
  CONFIG_TEST_VALUE,
  deletePlugin,
  dismissOverlays,
  expect,
  getPluginDetail,
  getPlugins,
  getSettingsValue,
  getTrustedAuthorFingerprints,
  openConsole,
  openedDialog,
  publishDemoEvent,
  resolveCredentials,
  resolveSampleFpkg,
  test,
  testPluginId,
  testTrustFingerprint,
  waitForConsoleReady
} from './fixtures';

/**
 * 真实宿主关键流程
 *
 * 全部请求都打到真实示例宿主：登录、插件列表/详情、安装、启停、重载、卸载、
 * 待处理、配置读写、事件/日志、受信作者批准与撤销。
 * 不做任何 `page.route` 拦截；数据由 fixtures 里的真实管理面登录会话读取。
 *
 * 安装与生命周期用例依赖 `sample-static-frontend.fpkg`：
 * - `backend/samples/artifacts/sample-static-frontend.fpkg`（pack-sample-plugins.ps1 产物），或
 * - `FURION_SAMPLE_FPKG` 指向的包。
 * 找不到时用例显式跳过并打印原因，不伪造通过。
 */

/** 轮询等待测试插件到达指定状态。 */
async function expectPluginState(
  request: Parameters<typeof getPluginDetail>[0],
  session: Parameters<typeof getPluginDetail>[1],
  state: string
): Promise<void> {
  await expect
    .poll(
      async () => {
        const detail = await getPluginDetail(request, session, testPluginId);
        return detail?.identity?.state ?? null;
      },
      { timeout: 60_000, message: `插件 ${testPluginId} 未到达状态 ${state}` }
    )
    .toBe(state);
}

test('登录：用真实宿主种子管理员登录并进入总览', async ({ page }) => {
  const credentials = resolveCredentials();
  await page.goto('zh-CN/login/', { waitUntil: 'domcontentloaded' });
  await expect(page.getByRole('heading', { name: '欢迎回来' })).toBeVisible();
  await expect(page.getByLabel('用户名')).toBeVisible();
  await expect(page.getByLabel('口令')).toBeVisible();

  await page.getByLabel('用户名').fill(credentials.username);
  await page.getByLabel('口令').fill(credentials.password);
  await page.getByRole('button', { name: '登录' }).click();

  await expect(page).toHaveURL(new RegExp('/overview/'), { timeout: 30_000 });
  await waitForConsoleReady(page);
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('总览');

  // 会话来自真实宿主：整页刷新后仍保持登录（走刷新令牌轮换）。
  await page.reload({ waitUntil: 'domcontentloaded' });
  await waitForConsoleReady(page);
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('总览');
});

test('总览与插件列表读取真实宿主数据', async ({ page, request, session }) => {
  await openConsole(page, session, 'zh-CN/overview/');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('总览');
  await expect(page.getByText('安装插件', { exact: true })).toBeVisible();
  await expect(page.getByText('打开插件工作区', { exact: true })).toBeVisible();

  const plugins = await getPlugins(request, session);
  expect(plugins.length, '真实宿主至少应有官方与样例插件在运行').toBeGreaterThan(0);

  await page.goto('zh-CN/plugins/', { waitUntil: 'domcontentloaded' });
  await waitForConsoleReady(page);
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('插件');
  // 桌面双栏：左栏为插件列表，行点击进入右侧详情。
  await expect(page.getByPlaceholder('搜索插件名称或标识')).toBeVisible();

  for (const pluginId of ['furion-identity', 'furion-sandbox', 'plugin-demo']) {
    await expect(page.getByText(pluginId, { exact: false }).first()).toBeVisible();
  }

  // 开发态插件详情：有能力展示，但不能从控制台启停/卸载。
  const developerRow = page.getByRole('listitem').filter({ hasText: 'plugin-demo' }).first();
  await expect(developerRow).toBeVisible();
  await developerRow.click();
  await expect(page).toHaveURL(/view=detail/);
  await expect(page.getByText('开发模式直载', { exact: true })).toBeVisible();
  await expect(page.getByRole('button', { name: '卸载', exact: true })).toHaveCount(0);
  await expect(page.getByRole('button', { name: '禁用', exact: true })).toHaveCount(0);
});

test('安装、禁用、启用、重载、卸载真实插件包', async ({ page, request, session }) => {
  const fpkg = resolveSampleFpkg();
  test.skip(
    fpkg === null,
    '未找到样例 .fpkg：先运行 pwsh backend/scripts/pack-sample-plugins.ps1，或设置 FURION_SAMPLE_FPKG 指向 .fpkg'
  );
  if (fpkg === null) return;

  // 插件禁用后详情页不再请求 /plugins/{id}/health（后端对未运行插件返回 404），
  // 因此这里不给予任何浏览器诊断豁免。
  const main = page.getByRole('main');

  // 清理上次中断可能留下的同名插件，保证本用例从干净状态开始。
  await deletePlugin(request, session, testPluginId);
  await expect
    .poll(async () => (await getPluginDetail(request, session, testPluginId)) === null, { timeout: 30_000 })
    .toBe(true);

  try {
    await openConsole(page, session, 'zh-CN/plugins/?view=install');
    await expect(page.getByRole('heading', { name: '安装插件' })).toBeVisible();

    const fileInput = page.locator('input[type=file]');
    await fileInput.setInputFiles(fpkg);
    await page.getByLabel('允许未签名包').check();
    await page.getByRole('button', { name: '开始安装' }).click();

    // 安装上传请求仍在进行时不能导航，否则浏览器中断请求会让宿主回滚本次安装。
    // 页面成功后自动跳到详情，这里以地址变化作为安装落地的界面证据。
    await expect(page).toHaveURL(/view=detail/, { timeout: 120_000 });
    await dismissOverlays(page);

    await expect
      .poll(
        async () => (await getPlugins(request, session)).some((plugin) => plugin.pluginId === testPluginId),
        { timeout: 90_000, message: '安装后插件未出现在真实宿主插件列表' }
      )
      .toBe(true);
    await expectPluginState(request, session, 'enabled');
    await waitForConsoleReady(page);
    await dismissOverlays(page);
    await expect(main.getByText('运行中').filter({ visible: true }).first()).toBeVisible();

    // 禁用（危险确认框）。
    await page.getByRole('button', { name: '禁用', exact: true }).click();
    const disableDialog = openedDialog(page);
    await expect(disableDialog).toBeVisible();
    await expect(disableDialog.getByText('禁用', { exact: false }).first()).toBeVisible();
    await disableDialog.getByRole('button', { name: '禁用插件' }).click();
    await expectPluginState(request, session, 'disabled');
    await page.reload({ waitUntil: 'domcontentloaded' });
    await waitForConsoleReady(page);
    await dismissOverlays(page);
    await expect(main.getByText('已禁用').filter({ visible: true }).first()).toBeVisible();

    // 启用（无确认框）。
    await page.getByRole('button', { name: '启用', exact: true }).click();
    await expectPluginState(request, session, 'enabled');
    await page.reload({ waitUntil: 'domcontentloaded' });
    await waitForConsoleReady(page);
    await dismissOverlays(page);
    await expect(main.getByText('运行中').filter({ visible: true }).first()).toBeVisible();

    // 升级（同版本包按原地重装受理）：从详情「更多操作」进入升级视图并重新上传同一包。
    await page.getByRole('button', { name: '更多操作', exact: true }).click();
    await page.getByRole('menuitem', { name: '升级' }).click();
    await expect(page).toHaveURL(/view=upgrade/);
    await page.locator('input[type=file]').setInputFiles(fpkg);
    await page.getByLabel('允许未签名包').check();
    await page.getByRole('button', { name: '开始升级' }).click();
    await expect(page).toHaveURL(/view=detail/, { timeout: 120_000 });
    await dismissOverlays(page);
    await expectPluginState(request, session, 'enabled');

    // 重载（确认框；详情页收在「更多操作」菜单里）。
    await page.getByRole('button', { name: '更多操作', exact: true }).click();
    await page.getByRole('menuitem', { name: '重载' }).click();
    const reloadDialog = openedDialog(page);
    await expect(reloadDialog).toBeVisible();
    await reloadDialog.getByRole('button', { name: '重载插件' }).click();
    await expect(page.getByText(/已重载|重载完成/).first()).toBeVisible({ timeout: 60_000 });
    await expectPluginState(request, session, 'enabled');

    // 卸载（危险确认框；默认保留插件数据；入口在「更多操作」菜单）。
    await page.getByRole('button', { name: '更多操作', exact: true }).click();
    await page.getByRole('menuitem', { name: '卸载' }).click();
    const uninstallDialog = openedDialog(page);
    await expect(uninstallDialog).toBeVisible();
    await expect(uninstallDialog.getByText('同时删除插件数据目录', { exact: false })).toBeVisible();
    await uninstallDialog.getByRole('button', { name: '卸载插件' }).click();
    await expect
      .poll(async () => (await getPluginDetail(request, session, testPluginId)) === null, {
        timeout: 90_000,
        message: '卸载后插件仍出现在真实宿主'
      })
      .toBe(true);

    await page.goto('zh-CN/plugins/', { waitUntil: 'domcontentloaded' });
    await waitForConsoleReady(page);
    await expect(page.getByText(testPluginId, { exact: false })).toHaveCount(0);
  } finally {
    // 用例中途失败时也尽量还原真实宿主状态，避免污染后续用例。
    await deletePlugin(request, session, testPluginId);
  }
});

test('待处理视图读取真实待重启/待清理/残留台账', async ({ page, request, session }) => {
  await openConsole(page, session, 'zh-CN/plugins/?view=attention');
  await expect(page.getByText('待重启', { exact: true }).first()).toBeVisible();
  await expect(page.getByText('待清理', { exact: true }).first()).toBeVisible();
  await expect(page.getByText('清理已放弃的残留').first()).toBeVisible();
  await expect(page.getByText('卸载残留', { exact: true }).first()).toBeVisible();

  for (const endpoint of ['/plugins/pending-restarts', '/plugins/pending-cleanup', '/plugins/residue']) {
    const response = await request.get(apiBase + endpoint, { headers: { Authorization: 'Bearer ' + session.accessToken } });
    expect(response.status(), endpoint + ' 应可读取').toBe(200);
    const payload = (await response.json()) as unknown;
    expect(Array.isArray(payload), endpoint + ' 应返回数组').toBe(true);
  }
});

test('受信作者：新增运行时批准并撤销（信任确认）', async ({ page, request, session }) => {
  await openConsole(page, session, 'zh-CN/plugins/?view=trusted-authors');
  await expect(page.getByRole('heading', { name: '受信作者' })).toBeVisible();

  await page.getByRole('button', { name: '新增受信作者' }).click();
  const dialog = openedDialog(page);
  await expect(dialog).toBeVisible();
  await dialog.getByLabel('64 位十六进制指纹').fill(testTrustFingerprint);
  await dialog.getByLabel('标签', { exact: false }).fill('e2e-real-host');
  await dialog.getByRole('button', { name: '新增受信作者' }).click();

  await expect
    .poll(async () => (await getTrustedAuthorFingerprints(request, session)).includes(testTrustFingerprint), {
      timeout: 30_000,
      message: '运行时受信作者未写入宿主'
    })
    .toBe(true);
  const row = page.getByRole('row').filter({ hasText: testTrustFingerprint }).first();
  await expect(row).toBeVisible();

  await row.getByRole('button', { name: '撤销' }).click();
  const revokeDialog = openedDialog(page);
  await expect(revokeDialog).toBeVisible();
  await revokeDialog.getByRole('button', { name: '撤销' }).click();
  await expect
    .poll(async () => (await getTrustedAuthorFingerprints(request, session)).includes(testTrustFingerprint), {
      timeout: 30_000,
      message: '撤销后运行时受信作者仍在宿主清单里'
    })
    .toBe(false);
});

test('事件与日志读到自己产生的真实运行时数据', async ({ page, request, session }) => {
  // 调用样例插件的匿名端点，让事件总线真实发布一次事件。
  await publishDemoEvent(request);

  await openConsole(page, session, 'zh-CN/observe/');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('观测');
  await expect(page.getByText('DemoPingEvent', { exact: false }).first()).toBeVisible({ timeout: 30_000 });

  await page.goto('zh-CN/observe/?view=logs', { waitUntil: 'domcontentloaded' });
  await waitForConsoleReady(page);
  await expect(page.getByRole('table')).toBeVisible();
  expect(await page.getByRole('row').count(), '真实宿主日志表应有数据行').toBeGreaterThan(1);
});

test('运行时配置读取并写入非敏感键（写后还原）', async ({ page, request, session }) => {
  await openConsole(page, session, 'zh-CN/runtime/?view=config');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('运行');
  await expect(page.getByPlaceholder('搜索配置键')).toBeVisible();
  expect(await page.getByRole('row').count(), '运行时配置应有数据行').toBeGreaterThan(2);

  // 只写非敏感键 Logging:LogLevel:Default，写完还原，避免把开发宿主日志级别留在调试态。
  await page.getByPlaceholder('搜索配置键').fill(CONFIG_TEST_KEY);
  const row = page.getByRole('row').filter({ hasText: CONFIG_TEST_KEY }).first();
  await expect(row).toBeVisible();
  await row.getByRole('button', { name: '写入' }).click();
  const dialog = openedDialog(page);
  await expect(dialog).toBeVisible();
  await dialog.getByLabel('新值').fill(CONFIG_TEST_VALUE);
  await dialog.getByRole('button', { name: '写入配置' }).click();
  await expect
    .poll(async () => getSettingsValue(request, session, CONFIG_TEST_KEY), {
      timeout: 30_000,
      message: '配置写入未在宿主生效'
    })
    .toBe(CONFIG_TEST_VALUE);

  const restoreRow = page.getByRole('row').filter({ hasText: CONFIG_TEST_KEY }).first();
  await restoreRow.getByRole('button', { name: '写入' }).click();
  const restoreDialog = openedDialog(page);
  await expect(restoreDialog).toBeVisible();
  await restoreDialog.getByLabel('新值').fill('Information');
  await restoreDialog.getByRole('button', { name: '写入配置' }).click();
  await expect
    .poll(async () => getSettingsValue(request, session, CONFIG_TEST_KEY), {
      timeout: 30_000,
      message: '配置还原失败，宿主日志级别可能停留在 ' + CONFIG_TEST_VALUE
    })
    .toBe('Information');
});
