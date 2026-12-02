import { render, screen } from '@testing-library/react';
import { NextIntlClientProvider } from 'next-intl';
import { describe, expect, it } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { OperationReceiptView } from '@/components/common/OperationReceiptView';
import type { OperationReceipt } from '@/lib/tasks/receipt';

/** 完成结论的回执；成功正文与状态标签同样需要展示。 */
const COMPLETED: OperationReceipt = {
  outcome: 'completed',
  messageKey: 'task.receipt.installed',
  caveatKey: null,
  nextStepKey: null,
  reason: null,
  targetVersion: null,
  detail: null
};

describe('操作回执正文', () => {
  it('完成结论同样渲染主文案', () => {
    render(
      <NextIntlClientProvider locale="zh-CN" messages={zhCN}>
        <OperationReceiptView receipt={COMPLETED} canRestart={false} onRestart={() => undefined} />
      </NextIntlClientProvider>
    );

    expect(screen.getByText(zhCN.task.receipt.installed)).toBeInTheDocument();
  });
});
