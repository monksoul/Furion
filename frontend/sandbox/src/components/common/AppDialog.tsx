'use client';

import type { ReactNode } from 'react';
import { Dialog, DialogHeader } from '@astryxdesign/core/Dialog';
import { Layout, LayoutContent, LayoutFooter } from '@astryxdesign/core/Layout';
import { DIALOG_MAX_HEIGHT, DIALOG_WIDTH, type DialogSize } from '@/lib/dialog';

/** 业务模态窗属性 */
export interface AppDialogProps {
  /** 是否打开 */
  isOpen: boolean;
  /** 打开状态变化回调 */
  onOpenChange: (open: boolean) => void;
  /** 标题 */
  title: string;
  /** 标题下的副标题 */
  subtitle?: string;
  /** 宽度档位 */
  size?: DialogSize;
  /** 标题前的内容 */
  startContent?: ReactNode;
  /** 固定页脚动作 */
  footer?: ReactNode;
  /** 正文内容 */
  children: ReactNode;
}

/** 统一样式的模态对话框，统一禁止点击遮罩关闭 */
export function AppDialog({
  isOpen,
  onOpenChange,
  title,
  subtitle,
  startContent,
  size = 'detail',
  footer,
  children,
}: AppDialogProps) {
  const close = (): void => onOpenChange(false);
  return (
    <Dialog
      isOpen={isOpen}
      onOpenChange={(next) => {
        if (!next) close();
      }}
      purpose="form"
      width={DIALOG_WIDTH[size]}
      maxHeight={DIALOG_MAX_HEIGHT}
    >
      {isOpen ? (
        <Layout
          height="fill"
          header={<DialogHeader title={title} subtitle={subtitle} startContent={startContent} onOpenChange={close} />}
          content={
            <LayoutContent isScrollable label={title}>
              {children}
            </LayoutContent>
          }
          footer={footer !== undefined ? <LayoutFooter>{footer}</LayoutFooter> : undefined}
        />
      ) : null}
    </Dialog>
  );
}
