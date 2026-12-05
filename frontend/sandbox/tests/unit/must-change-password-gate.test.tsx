import { screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { ConsoleShell } from '@/components/shell/ConsoleShell';
import { renderWithIntl, resetConsoleSession, signIn } from '../support/render';

vi.mock('next/navigation', () => ({
  useRouter: () => ({ push: vi.fn(), replace: vi.fn() }),
  usePathname: () => '/zh-CN/overview/',
}));

describe('强制改密门', () => {
  afterEach(() => {
    resetConsoleSession();
  });

  it('账号处于强制改密状态时只渲染改密门，不挂载工作区内容', async () => {
    signIn({}, true);
    renderWithIntl(
      <ConsoleShell locale="zh-CN">
        <div>工作区内容</div>
      </ConsoleShell>,
    );

    expect(await screen.findByRole('heading', { name: zhCN.auth.mustChangePasswordTitle })).toBeInTheDocument();
    expect(screen.getByText(zhCN.auth.mustChangePasswordDescription)).toBeInTheDocument();
    expect(screen.getByLabelText(/^当前口令/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.account.changePassword })).toBeInTheDocument();
    expect(screen.queryByText('工作区内容')).toBeNull();
  });

  it('令牌声明了管理权限但宿主拒绝引导探测时渲染阻断门，不挂载工作区内容', async () => {
    signIn({}, false, true);
    renderWithIntl(
      <ConsoleShell locale="zh-CN">
        <div>工作区内容</div>
      </ConsoleShell>,
    );

    expect(await screen.findByRole('heading', { name: zhCN.auth.manageBlockedTitle })).toBeInTheDocument();
    expect(screen.getByText(zhCN.auth.manageBlockedDescription)).toBeInTheDocument();
    expect(screen.getByLabelText(/^当前口令/)).toBeInTheDocument();
    expect(screen.queryByText('工作区内容')).toBeNull();
  });
});
