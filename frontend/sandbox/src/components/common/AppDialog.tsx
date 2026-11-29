'use client';

import type { ReactNode } from 'react';
import { Dialog, DialogHeader } from '@astryxdesign/core/Dialog';
import { Layout, LayoutContent, LayoutFooter } from '@astryxdesign/core/Layout';
import { DIALOG_MAX_HEIGHT, DIALOG_WIDTH, type DialogSize } from '@/lib/dialog';

/** 业务模态窗属性。 */
export interface AppDialogProps {
  /** 是否打开。 */
  isOpen: boolean;
  /** 打开状态变化回调。 */
  onOpenChange: (open: boolean) => void;
  /** 标题，同时作为对话框可访问名。 */
  title: string;
  /** 标题下的次要说明。 */
  subtitle?: string;
  /** 宽度档位，默认详情档。 */
  size?: DialogSize;
  /** 固定页脚动作；省略时只显示关闭按钮。 */
  footer?: ReactNode;
  /** 正文内容，超出高度时内部滚动。 */
  children: ReactNode;
}

/**
 * 统一模态窗
 *
 * 固定标题、可滚动正文与固定页脚，宽度与高度按 {@link '@/lib/dialog'} 的档位；
 * 业务只提供标题、正文与页脚动作，不各自重写对话框骨架。
 */
export function AppDialog({ isOpen, onOpenChange, title, subtitle, size = 'detail', footer, children }: AppDialogProps) {
  const close = (): void => onOpenChange(false);
  return (
    <Dialog
      isOpen={isOpen}
      onOpenChange={(next) => { if (!next) close(); }}
      width={DIALOG_WIDTH[size]}
      maxHeight={DIALOG_MAX_HEIGHT}
    >
      {isOpen ? (
        <Layout
          header={<DialogHeader title={title} subtitle={subtitle} onOpenChange={close} />}
          content={<LayoutContent isScrollable label={title}>{children}</LayoutContent>}
          footer={footer !== undefined ? <LayoutFooter>{footer}</LayoutFooter> : undefined}
        />
      ) : null}
    </Dialog>
  );
}
