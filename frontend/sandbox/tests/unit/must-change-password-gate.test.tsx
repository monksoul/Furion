import { screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { ConsoleShell } from '@/components/shell/ConsoleShell';
import { renderWithIntl, resetConsoleSession, signIn } from '../support/render';

vi.mock('next/navigation', () => ({
  useRouter: () => ({ push: vi.fn(), replace: vi.fn() }),
  usePathname: () => '/zh-CN/overview/',
}));

describe('受管访问阻断门', () => {
  afterEach(() => {
    resetConsoleSession();
  });

  it('令牌声明了管理权限但宿主拒绝引导探测时渲染访问阻断门，不挂载工作区内容', async () => {
    signIn({}, true);
    renderWithIntl(
      <ConsoleShell locale="zh-CN">
        <div>工作区内容</div>
      </ConsoleShell>,
    );

    expect(await screen.findByRole('heading', { name: zhCN.auth.manageBlockedTitle })).toBeInTheDocument();
    expect(screen.getByText(zhCN.auth.accessBlockedDescription)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.common.retry })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.account.signOut })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.commandBar.language })).toBeInTheDocument();
    expect(screen.queryByLabelText(zhCN.account.currentPassword)).toBeNull();
    expect(screen.queryByText('工作区内容')).toBeNull();
  });

  it('必须修改口令时渲染口令表单与相应说明', async () => {
    signIn({}, false, true);
    renderWithIntl(
      <ConsoleShell locale="zh-CN">
        <div>工作区内容</div>
      </ConsoleShell>,
    );

    expect(await screen.findByRole('heading', { name: zhCN.auth.manageBlockedTitle })).toBeInTheDocument();
    expect(screen.getByText(zhCN.auth.manageBlockedDescription)).toBeInTheDocument();
    expect(screen.getByLabelText(/^当前口令/)).toBeInTheDocument();
    expect(screen.getByLabelText(/^新口令/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.account.signOut })).toBeInTheDocument();
    expect(screen.queryByText('工作区内容')).toBeNull();
  });
});
