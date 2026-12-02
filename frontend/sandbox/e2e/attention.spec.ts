import { expect, test } from '@playwright/test';
import { mockConsole } from './support/fixtures';
import { openConsole, waitForContent } from './support/wait';

/** 可滚动元素探测结果 */
interface ScrollProbeResult {
  documentScrolls: boolean;
  bodyScrolls: boolean;
  items: Array<{
    tag: string;
    role: string | null;
    label: string | null;
    scrollHeight: number;
    clientHeight: number;
  }>;
}

/** 可滚动元素：overflow-y 为 auto/scroll 且内容高于自身 */
const SCROLLABLES_PROBE = `(() => {
  const isScrollable = (element) => {
    const style = window.getComputedStyle(element);
    const overflowY = style.overflowY;
    return (overflowY === 'auto' || overflowY === 'scroll') && element.scrollHeight > element.clientHeight + 1;
  };
  const elements = Array.from(document.querySelectorAll('body *')).filter(isScrollable);
  return {
    documentScrolls: document.documentElement.scrollHeight > window.innerHeight + 1,
    bodyScrolls: document.body.scrollHeight > window.innerHeight + 1,
    items: elements.map((element) => ({
      tag: element.tagName.toLowerCase(),
      role: element.getAttribute('role'),
      label: element.getAttribute('aria-label'),
      scrollHeight: element.scrollHeight,
      clientHeight: element.clientHeight
    }))
  };
})()`;

/** 把可滚动容器滚到底部 */
const SCROLL_TO_END = `(() => {
  const target = Array.from(document.querySelectorAll('body *')).find((element) => {
    const style = window.getComputedStyle(element);
    return (style.overflowY === 'auto' || style.overflowY === 'scroll') && element.scrollHeight > element.clientHeight + 1;
  });
  if (!(target instanceof HTMLElement)) return false;
  target.scrollTop = target.scrollHeight;
  return true;
})()`;

/** 读取可滚动容器的 scrollTop */
const READ_SCROLL_TOP = `(() => {
  const target = Array.from(document.querySelectorAll('body *')).find((element) => {
    const style = window.getComputedStyle(element);
    return (style.overflowY === 'auto' || style.overflowY === 'scroll') && element.scrollHeight > element.clientHeight + 1;
  });
  return target instanceof HTMLElement ? target.scrollTop : -1;
})()`;

test('插件页桌面端只有一个滚动容器且页头固定', async ({ page }) => {
  await mockConsole(page);
  await page.setViewportSize({ width: 1440, height: 900 });
  await openConsole(page, 'zh-CN/plugins/?view=detail&id=demo');
  const heading = page.getByRole('heading', { name: '插件', exact: true });
  await expect(heading).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Demo', exact: true }).first()).toBeVisible();
  // 详情数据出现后探测滚动容器与高度
  await waitForContent([page.getByText('示例插件')]);

  const before = (await page.evaluate(SCROLLABLES_PROBE)) as ScrollProbeResult;
  // 页面本身不滚动，滚动发生在 LayoutContent（role=group，label=插件）
  expect(before.documentScrolls).toBe(false);
  expect(before.bodyScrolls).toBe(false);
  expect(before.items).toHaveLength(1);
  expect(before.items[0]?.role).toBe('group');
  expect(before.items[0]?.label).toBe('插件');
  expect(before.items[0]?.scrollHeight ?? 0).toBeGreaterThan(before.items[0]?.clientHeight ?? 0);

  // 滚到底部后页头位置不变，页头在 Layout header 槽里
  const headingBefore = await heading.boundingBox();
  expect(await page.evaluate(SCROLL_TO_END)).toBe(true);
  // 等滚动位移大于 0，不用固定 200ms
  await expect.poll(() => page.evaluate(READ_SCROLL_TOP)).toBeGreaterThan(0);
  const headingAfter = await heading.boundingBox();
  expect(headingAfter?.y ?? -1).toBeCloseTo(headingBefore?.y ?? -2, 0);
  await expect(heading).toBeVisible();

  const after = (await page.evaluate(SCROLLABLES_PROBE)) as ScrollProbeResult;
  expect(after.items).toHaveLength(1);
});

test('总览待处理里的诊断打开残留诊断对话框而不是插件详情', async ({ page }) => {
  await mockConsole(page);
  await openConsole(page, 'zh-CN/overview/');

  // 按钮来自 mock 数据，可见即数据已到达
  const diagnose = page.getByRole('button', { name: '查看残留诊断' }).first();
  await expect(diagnose).toBeVisible();
  await expect(page.getByRole('button', { name: '打开健康详情' }).first()).toBeVisible();
  await diagnose.click();

  const dialog = page.getByRole('dialog').filter({ has: page.getByRole('heading', { name: '残留诊断' }) });
  await expect(dialog).toBeVisible();
  await expect(dialog.getByText('待重启收尾', { exact: true })).toBeVisible();
  await expect(dialog.getByText('需重启宿主收尾，重启后才会真正回收。')).toBeVisible();
  // 诊断结束后仍停留在总览页
  await expect(page).toHaveURL(/\/overview\//);
});

test('总览待处理里的重启宿主直接确认并打开任务托盘', async ({ page }) => {
  await mockConsole(page);
  await openConsole(page, 'zh-CN/overview/');

  await page.getByRole('button', { name: '重启宿主' }).first().click();
  // 关闭的弹层仍在 DOM 里，用 alertdialog 角色只命中打开的那个
  const confirm = page.getByRole('alertdialog');
  await expect(confirm).toBeVisible();
  await expect(confirm.getByText('重启宿主？')).toBeVisible();
  await expect(page.getByRole('button', { name: '重启并等待恢复' })).toBeVisible();
  await page.getByRole('button', { name: '重启并等待恢复' }).click();

  // 留在总览页，任务进入托盘
  await expect(page).toHaveURL(/\/overview\//);
  await expect(page.getByRole('heading', { name: '任务' })).toBeVisible();
  await expect(page.getByText('重启 · 宿主')).toBeVisible();
});

test('待处理抽屉按条目类型给出不同动作，健康类打开健康详情', async ({ page }) => {
  await mockConsole(page);
  await openConsole(page, 'zh-CN/overview/');

  // 顶栏计数按钮的名字带数字，限定在 banner 里查找
  await page.getByRole('banner').getByRole('button', { name: /^待处理/ }).click();
  const drawer = page.getByRole('dialog', { name: '待处理' });
  await expect(drawer).toBeVisible();
  await expect(drawer.getByRole('button', { name: '打开健康详情' }).first()).toBeVisible();
  await expect(drawer.getByRole('button', { name: '查看残留诊断' }).first()).toBeVisible();
  await expect(drawer.getByRole('button', { name: '查看待处理' }).first()).toBeVisible();

  await drawer.getByRole('button', { name: '打开健康详情' }).first().click();
  await expect(page.getByRole('heading', { name: '健康详情' })).toBeVisible();
  await expect(page.getByText('token-store')).toBeVisible();
  await expect(page).toHaveURL(/\/overview\//);
});
