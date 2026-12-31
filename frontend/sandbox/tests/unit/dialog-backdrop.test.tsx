import { fireEvent, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { AppDialog } from '@/components/common/AppDialog';
import { ConfirmDialog } from '@/components/common/ConfirmDialog';
import { renderWithIntl } from '../support/render';

function pressBackdrop(dialog: HTMLElement): void {
  fireEvent.pointerDown(dialog);
  fireEvent.pointerUp(dialog);
  fireEvent.click(dialog);
}

describe('对话框遮罩关闭策略', () => {
  it('AppDialog 点击遮罩不关闭', () => {
    const onOpenChange = vi.fn();
    renderWithIntl(
      <AppDialog isOpen onOpenChange={onOpenChange} title="详情">
        <div>内容</div>
      </AppDialog>,
    );

    pressBackdrop(screen.getByRole('dialog'));
    expect(onOpenChange).not.toHaveBeenCalled();
  });

  it('简单确认框点击遮罩不关闭', () => {
    const onOpenChange = vi.fn();
    renderWithIntl(
      <ConfirmDialog
        isOpen
        onOpenChange={onOpenChange}
        title="删除？"
        description="删除后不能恢复"
        actionLabel="删除"
        onAction={vi.fn()}
      />,
    );

    pressBackdrop(screen.getByRole('alertdialog'));
    expect(onOpenChange).not.toHaveBeenCalled();
  });

  it('带附加内容的确认框点击遮罩不关闭', () => {
    const onOpenChange = vi.fn();
    renderWithIntl(
      <ConfirmDialog
        isOpen
        onOpenChange={onOpenChange}
        title="卸载？"
        description="默认保留数据"
        actionLabel="卸载"
        onAction={vi.fn()}
        extraContent={<div>附加选项</div>}
      />,
    );

    pressBackdrop(screen.getByRole('dialog'));
    expect(onOpenChange).not.toHaveBeenCalled();
  });
});
