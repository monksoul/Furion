import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { PluginDocumentsPanel } from '@/components/plugins/PluginDocumentsPanel';
import { renderWithIntl } from '../support/render';

describe('插件根文档渲染', () => {
  it('README 按 Markdown 渲染', () => {
    renderWithIntl(
      <PluginDocumentsPanel
        documents={{
          readme: '# Demo plugin\n\nA **sample** plugin.\n\n## Usage\n\nUse it.',
          license: null,
          changelog: null,
        }}
      />,
    );

    expect(screen.getByRole('heading', { name: 'Demo plugin' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Usage' })).toBeInTheDocument();
    expect(screen.getByText('sample')).toBeInTheDocument();
    expect(screen.queryByText('# Demo plugin')).not.toBeInTheDocument();
  });

  it('没有 README 时保留许可证原文', () => {
    renderWithIntl(<PluginDocumentsPanel documents={{ readme: null, license: 'MIT', changelog: null }} />);

    expect(screen.getByText('MIT')).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Demo plugin' })).not.toBeInTheDocument();
  });

  it('CHANGELOG 按 Markdown 渲染，LICENSE 保持原文', async () => {
    renderWithIntl(
      <PluginDocumentsPanel
        documents={{
          readme: null,
          license: 'MIT License',
          changelog: '## 1.1.0\n\n- Added **markdown** rendering.',
        }}
      />,
    );

    const user = userEvent.setup();
    await user.click(screen.getByRole('button', { name: /CHANGELOG/ }));
    expect(await screen.findByRole('heading', { name: '1.1.0' })).toBeInTheDocument();
    expect(screen.getByText('markdown')).toBeInTheDocument();
    expect(screen.queryByText('## 1.1.0')).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: /LICENSE/ }));
    expect(await screen.findByText('MIT License')).toBeInTheDocument();
  });

  it('空文档显示空态', () => {
    renderWithIntl(<PluginDocumentsPanel documents={{ readme: ' ', license: null, changelog: null }} />);
    expect(screen.getByText('插件没有提供文档。')).toBeInTheDocument();
  });

  it('README 折叠区默认展开', () => {
    renderWithIntl(<PluginDocumentsPanel documents={{ readme: '# Title\n\nBody', license: null, changelog: null }} />);
    const trigger = screen.getByRole('button', { name: /README/ });
    expect(trigger).toHaveAttribute('aria-expanded', 'true');
    expect(trigger.querySelector('[role="separator"]')).not.toBeNull();
    expect(screen.queryByText('# Title')).not.toBeInTheDocument();
  });
});
