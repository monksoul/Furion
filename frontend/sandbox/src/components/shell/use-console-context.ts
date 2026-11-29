'use client';

import { useTranslations } from 'next-intl';
import { usePlugins } from '@/lib/api/hooks';
import { useSelectedWorkspace } from '@/hooks/use-workspace';
import { useQueryParams } from '@/lib/query';
import { useSession } from '@/stores/session';
import type { AppLocale, Workspace } from '@/lib/constants';

/** 命令栏与命令面板共用的当前位置描述。 */
export interface ConsoleContext {
  /** 当前工作区标识；地址不在已知工作区时为 null。 */
  workspace: Workspace | null;
  /** 工作区名称，已按当前语言翻译。 */
  workspaceLabel: string;
  /** 详情标题，例如插件名称；不在详情视图时为 null。 */
  detailTitle: string | null;
}

/**
 * 读取当前工作区与详情标题。
 *
 * 插件详情用已加载的插件名称作为标题；列表未返回该插件时退回插件标识。
 * 其它工作区没有详情层，detailTitle 恒为 null。
 *
 * @param locale 当前语言
 * @returns 工作区标识、工作区名称与详情标题
 */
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
