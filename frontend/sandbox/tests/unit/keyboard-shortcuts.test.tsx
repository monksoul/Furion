import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { ShortcutsDialog } from '@/components/shell/ShortcutsDialog';
import { useKeyboardShortcuts } from '@/hooks/use-keyboard-shortcuts';
import { NAVIGATION_SHORTCUTS } from '@/lib/shortcuts';
import { useUi } from '@/stores/ui';
import { applyTestTokens, renderWithIntl, resetConsoleSession, signIn } from '../support/render';

const routerPush = vi.hoisted(() => vi.fn());
vi.mock('next/navigation', () => ({ useRouter: () => ({ push: routerPush }) }));

function ShortcutProbe() {
  useKeyboardShortcuts({ locale: 'zh-CN' });
  return <span>probe</span>;
}

describe('全局快捷键跳转', () => {
  beforeEach(() => {
    applyTestTokens();
    routerPush.mockClear();
    useUi.setState({ paletteOpen: false, shortcutsOpen: false, attentionOpen: false, taskTrayOpen: false });
  });

  afterEach(() => {
    resetConsoleSession();
  });

  it('G 加字母跳到对应工作区', async () => {
    signIn();
    renderWithIntl(<ShortcutProbe />);

    await userEvent.keyboard('gc');

    expect(routerPush).toHaveBeenCalledWith('/zh-CN/access/');
  });

  it('应用与账户、关于工作区都有跳转键', async () => {
    signIn();
    renderWithIntl(<ShortcutProbe />);

    await userEvent.keyboard('ga');
    expect(routerPush).toHaveBeenLastCalledWith('/zh-CN/apps/');
    await userEvent.keyboard('gu');
    expect(routerPush).toHaveBeenLastCalledWith('/zh-CN/account/');
    await userEvent.keyboard('gi');
    expect(routerPush).toHaveBeenLastCalledWith('/zh-CN/about/');
  });

  it('只有审计权限时 G C 仍可进入访问工作区', async () => {
    signIn({ accessView: false, auditsView: true });
    renderWithIntl(<ShortcutProbe />);

    await userEvent.keyboard('gc');

    expect(routerPush).toHaveBeenCalledWith('/zh-CN/access/');
  });

  it('缺少权限时不跳转', async () => {
    signIn({ accessView: false, auditsView: false, pluginsView: false });
    renderWithIntl(<ShortcutProbe />);

    await userEvent.keyboard('gc');
    await userEvent.keyboard('gp');

    expect(routerPush).not.toHaveBeenCalled();
  });

  it('未知字母不跳转', async () => {
    signIn();
    renderWithIntl(<ShortcutProbe />);

    await userEvent.keyboard('gz');

    expect(routerPush).not.toHaveBeenCalled();
  });
});

describe('快捷键参考对话框', () => {
  beforeEach(() => {
    applyTestTokens();
    useUi.setState({ paletteOpen: false, shortcutsOpen: true, attentionOpen: false, taskTrayOpen: false });
  });

  afterEach(() => {
    resetConsoleSession();
    useUi.setState({ paletteOpen: false, shortcutsOpen: false, attentionOpen: false, taskTrayOpen: false });
  });

  it('列出全部工作区跳转', async () => {
    signIn();
    renderWithIntl(<ShortcutsDialog />);

    expect(await screen.findByRole('dialog')).toBeInTheDocument();
    for (const shortcut of NAVIGATION_SHORTCUTS) {
      expect(screen.getByText(zhCN.shortcuts[shortcut.key as keyof typeof zhCN.shortcuts])).toBeInTheDocument();
    }
  });

  it('只列出当前账号可用的跳转', async () => {
    signIn({
      accessView: false,
      auditsView: false,
      observabilityView: false,
      pluginsView: false,
      settingsView: false,
      hostRestart: false,
      hostView: false,
    });
    renderWithIntl(<ShortcutsDialog />);

    expect(await screen.findByRole('dialog')).toBeInTheDocument();
    expect(screen.getByText(zhCN.shortcuts.overview)).toBeInTheDocument();
    expect(screen.getByText(zhCN.shortcuts.account)).toBeInTheDocument();
    expect(screen.queryByText(zhCN.shortcuts.access)).toBeNull();
    expect(screen.queryByText(zhCN.shortcuts.observe)).toBeNull();
    expect(screen.queryByText(zhCN.shortcuts.plugins)).toBeNull();
    expect(screen.queryByText(zhCN.shortcuts.runtime)).toBeNull();
  });
});
