import type { FeedPackage } from '@/lib/api/schemas';

/** 包操作方式 */
export type FeedActionMode = 'install' | 'upgrade';

/** 包动作文案键 */
export type FeedActionLabelKey = 'install' | 'upgrade' | 'downgrade' | 'switchVersion';

/** 版本动作计划 */
export interface FeedVersionActionPlan {
  /** 操作方式 */
  mode: FeedActionMode;
  /** 是否允许降级 */
  allowDowngrade: boolean;
  /** 按钮文案键 */
  labelKey: FeedActionLabelKey;
}

/** 构造包动作忙碌键 */
export function feedActionKey(sourceId: string, pluginId: string, version: string): string {
  return sourceId + ':' + pluginId + ':' + version;
}

/** 解析指定版本的安装或升级动作 */
export function resolveFeedVersionAction(item: FeedPackage, version: string): FeedVersionActionPlan | null {
  if (item.installedVersion === version) {
    return null;
  }

  if (!item.installed) {
    return { mode: 'install', allowDowngrade: false, labelKey: 'install' };
  }

  const installedIndex = item.versions.findIndex((candidate) => candidate.version === item.installedVersion);
  const targetIndex = item.versions.findIndex((candidate) => candidate.version === version);
  if (installedIndex >= 0 && targetIndex >= 0 && targetIndex !== installedIndex) {
    const newer = targetIndex < installedIndex;
    return {
      mode: 'upgrade',
      allowDowngrade: !newer,
      labelKey: newer ? 'upgrade' : 'downgrade',
    };
  }

  return { mode: 'upgrade', allowDowngrade: true, labelKey: 'switchVersion' };
}
