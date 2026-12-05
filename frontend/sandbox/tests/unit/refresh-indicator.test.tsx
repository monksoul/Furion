import { screen, waitFor } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { AsyncSection } from '@/components/common/AsyncSection';
import { PageLayout } from '@/components/common/PageLayout';
import { renderWithIntl } from '../support/render';

describe('刷新提示', () => {
  it('页面内多个数据区域只显示一个头部刷新提示', async () => {
    renderWithIntl(
      <PageLayout title="运行" description="宿主状态">
        <AsyncSection isLoading={false} isValidating hasData error={null}>
          <div>宿主</div>
        </AsyncSection>
        <AsyncSection isLoading={false} isValidating hasData error={null}>
          <div>健康检查</div>
        </AsyncSection>
      </PageLayout>,
    );

    await waitFor(() => expect(screen.getAllByText('正在刷新')).toHaveLength(1));
  });

  it('不在 PageLayout 内时保留局部刷新提示且不重复显示文本', async () => {
    renderWithIntl(
      <AsyncSection isLoading={false} isValidating hasData error={null}>
        <div>正文</div>
      </AsyncSection>,
    );

    await waitFor(() => expect(screen.getAllByText('正在刷新')).toHaveLength(1));
  });
});
