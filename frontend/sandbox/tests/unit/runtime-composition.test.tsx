import type { ReactNode } from 'react';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { NextIntlClientProvider } from 'next-intl';
import { SWRConfig } from 'swr';
import { LayerProvider } from '@astryxdesign/core/Layer';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { RuntimeView } from '@/components/runtime/RuntimeView';
import { applyTestTokens, resetConsoleSession, signIn } from '../support/render';
import { stubApi } from '../support/api';

const queryState = vi.hoisted(() => ({ params: new URLSearchParams() }));
vi.mock('@/lib/query', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/lib/query')>();
  return { ...actual, useQueryParams: () => queryState.params };
});
vi.mock('next/dynamic', () => ({ default: () => () => null }));

const COMPOSITION = {
  modules: [
    {
      index: 1,
      moduleTypeName: 'Demo.HostModule',
      assemblyName: 'Demo.Host',
      pluginId: null,
      source: 'platform',
      afterTypeNames: ['Demo.BaseModule'],
      beforeTypeNames: ['Demo.TailModule'],
    },
  ],
  services: [
    {
      serviceTypeName: 'Demo.IService',
      serviceAssemblyName: 'Demo.Abstractions',
      implementationTypeName: 'Demo.Service',
      lifetime: 'singleton',
      source: 'host',
      count: 1,
    },
    {
      serviceTypeName: 'Demo.IReporter',
      serviceAssemblyName: 'Demo.Abstractions',
      implementationTypeName: null,
      lifetime: 'scoped',
      source: 'host',
      count: 2,
    },
    {
      serviceTypeName: 'Other.ITool',
      serviceAssemblyName: 'Other.Lib',
      implementationTypeName: 'Other.Tool',
      lifetime: 'transient',
      source: 'plugin',
      count: 1,
    },
  ],
};

function renderConsole(ui: ReactNode) {
  return render(
    <NextIntlClientProvider locale="zh-CN" messages={zhCN}>
      <SWRConfig value={{ provider: () => new Map(), dedupingInterval: 0 }}>
        <LayerProvider>{ui}</LayerProvider>
      </SWRConfig>
    </NextIntlClientProvider>,
  );
}

describe('运行工作区装配视图', () => {
  beforeEach(() => {
    applyTestTokens();
    queryState.params = new URLSearchParams();
    window.history.replaceState({}, '', '/zh-CN/runtime/');
    signIn();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
  });

  it('深链到装配视图时展示模块与按程序集分组的服务注册', async () => {
    queryState.params = new URLSearchParams('view=composition');
    const requested = stubApi([
      { path: '/host/composition', body: COMPOSITION },
      { path: '/plugins', body: { items: [] } },
    ]);
    renderConsole(<RuntimeView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.runtime.compositionDescription)).toBeInTheDocument();
    expect(screen.getByRole('radio', { name: zhCN.runtime.compositionView })).toBeInTheDocument();
    expect(await screen.findByText('Demo.HostModule')).toBeInTheDocument();
    expect(screen.getByText('Demo.IService')).toBeInTheDocument();
    expect(screen.getByText(zhCN.runtime.compositionSourcePlatform)).toBeInTheDocument();
    expect(
      screen.getByText(zhCN.runtime.compositionAfterTypes.replace('{names}', 'Demo.BaseModule')),
    ).toBeInTheDocument();
    expect(
      screen.getByText(zhCN.runtime.compositionBeforeTypes.replace('{names}', 'Demo.TailModule')),
    ).toBeInTheDocument();
    expect(screen.getByText(zhCN.runtime.compositionLifetimeSingleton)).toBeInTheDocument();
    expect(screen.getByText('Demo.Abstractions')).toBeInTheDocument();
    expect(screen.getByText('Other.Lib')).toBeInTheDocument();
    expect(screen.getByText(zhCN.runtime.compositionServiceGroupCount.replace('{count}', '2'))).toBeInTheDocument();
    expect(screen.getByText(zhCN.runtime.compositionServiceGroupCount.replace('{count}', '1'))).toBeInTheDocument();
    const groupHeader = screen.getByText('Demo.Abstractions').parentElement;
    expect(groupHeader?.firstElementChild?.textContent).toContain('Demo.Abstractions');
    expect(groupHeader?.querySelector('[role="separator"]')).not.toBeNull();
    expect(screen.queryByRole('separator', { name: /Demo.Abstractions|Other.Lib/ })).toBeNull();

    const groupTrigger = screen.getByText('Demo.Abstractions').closest('button');
    expect(groupTrigger).toHaveAttribute('aria-expanded', 'false');
    await userEvent.click(groupTrigger as HTMLButtonElement);
    expect(groupTrigger).toHaveAttribute('aria-expanded', 'true');
    await userEvent.click(groupTrigger as HTMLButtonElement);
    expect(groupTrigger).toHaveAttribute('aria-expanded', 'false');
    expect(requested).toContain('/host/composition');
  });

  it('缺少 host.view 时回退到其他视图并给出权限提示', async () => {
    signIn({ hostView: false });
    queryState.params = new URLSearchParams('view=composition');
    const requested = stubApi([]);
    renderConsole(<RuntimeView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.runtime.compositionViewForbidden)).toBeInTheDocument();
    expect(screen.getByText(zhCN.runtime.compositionViewForbiddenDescription)).toBeInTheDocument();
    expect(requested).not.toContain('/host/composition');
  });
});
