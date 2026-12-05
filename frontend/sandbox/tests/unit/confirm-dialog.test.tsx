import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { ConfirmDialog } from '@/components/common/ConfirmDialog';
import { renderWithIntl, resetConsoleSession } from '../support/render';

function renderSystemConfirm(requireMatch = 'furion-identity') {
  const onAction = vi.fn();
  renderWithIntl(
    <ConfirmDialog
      isOpen
      onOpenChange={vi.fn()}
      title="禁用 Identity？"
      description="插件端点会立即下线。"
      actionLabel="禁用插件"
      onAction={onAction}
      requireMatch={requireMatch}
    />,
  );
  return { onAction };
}

describe('系统插件确认框', () => {
  afterEach(() => {
    resetConsoleSession();
  });

  it('必须逐字输入插件标识才允许执行', async () => {
    const { onAction } = renderSystemConfirm();

    const action = screen.getByRole('button', { name: '禁用插件' });
    expect(action).toHaveAttribute('aria-disabled', 'true');
    expect(screen.getByText('furion-identity').tagName).toBe('U');

    const input = screen.getByLabelText('输入插件标识');
    await userEvent.type(input, 'furion');
    expect(action).toHaveAttribute('aria-disabled', 'true');

    await userEvent.type(input, '-identity');
    expect(action).not.toHaveAttribute('aria-disabled', 'true');

    await userEvent.click(action);
    expect(onAction).toHaveBeenCalledTimes(1);
  });
});
