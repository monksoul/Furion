'use client';

import { useTranslations } from 'next-intl';
import { usePlugins } from '@/lib/api/hooks';
import { useSelectedWorkspace } from '@/hooks/use-workspace';
import { useQueryParams } from '@/lib/query';
import { useSession } from '@/stores/session';
import type { AppLocale, Workspace } from '@/lib/constants';

/** 命令栏与命令面板共用的当前位置描述 */
export interface ConsoleContext {
  /** 当前工作区标识 */
  workspace: Workspace | null;
  /** 工作区名称 */
  workspaceLabel: string;
  /** 详情标题 */
  detailTitle: string | null;
}

/** 读取当前工作区标识、名称与详情标题 */
export function useConsoleContext(locale: AppLocale): ConsoleContext {
  const rail = useTranslations('rail');
  const workspace = useSelectedWorkspace(locale);
  const params = useQueryParams();
  const account = useSession((state) => state.account);
  const pluginId = params.get('id');
  const isPluginDetail = workspace === 'plugins' && params.get('view') === 'detail' && pluginId !== null;
  const plugins = usePlugins(isPluginDetail && account?.capabilities.pluginsView === true);

  const pluginName = isPluginDetail
    ? plugins.data?.items.find((item) => item.pluginId === pluginId)?.name
    : undefined;

  return {
    workspace,
    workspaceLabel: workspace === null ? '' : rail(workspace),
    detailTitle: isPluginDetail ? (pluginName ?? pluginId) : null
  };
}
