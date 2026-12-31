'use client';

import { useTranslations } from 'next-intl';
import { Banner } from '@astryxdesign/core/Banner';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import {
  MAX_APP_SETTINGS_ALIAS_LENGTH,
  MAX_APP_SETTINGS_GROUPS,
  MAX_APP_SETTINGS_GROUP_NAME_LENGTH,
  MAX_APP_SETTINGS_PINNED,
  MAX_APP_SETTINGS_PLUGINS_PER_GROUP,
  type AppSettingsIssueKey,
} from '@/lib/apps-settings-validation';

/** 应用设置校验错误列表属性 */
export interface AppSettingsIssuesProps {
  /** 校验错误键列表 */
  issues: readonly AppSettingsIssueKey[];
}

/** 应用设置校验错误列表 */
export function AppSettingsIssues({ issues }: AppSettingsIssuesProps) {
  const t = useTranslations('apps.settings');
  if (issues.length === 0) return null;
  const message = (issue: AppSettingsIssueKey): string => {
    switch (issue) {
      case 'tooManyPinned':
        return t('tooManyPinned', { limit: MAX_APP_SETTINGS_PINNED });
      case 'tooManyGroups':
        return t('tooManyGroups', { limit: MAX_APP_SETTINGS_GROUPS });
      case 'groupNameRequired':
        return t('groupNameRequired');
      case 'groupNameTooLong':
        return t('groupNameTooLong', { limit: MAX_APP_SETTINGS_GROUP_NAME_LENGTH });
      case 'tooManyPluginsInGroup':
        return t('tooManyPluginsInGroup', { limit: MAX_APP_SETTINGS_PLUGINS_PER_GROUP });
      case 'tooManyUngrouped':
        return t('tooManyUngrouped', { limit: MAX_APP_SETTINGS_PLUGINS_PER_GROUP });
      case 'tooManyAliases':
        return t('tooManyAliases', { limit: MAX_APP_SETTINGS_PLUGINS_PER_GROUP });
      default:
        return t('aliasTooLong', { limit: MAX_APP_SETTINGS_ALIAS_LENGTH });
    }
  };
  return (
    <Banner role="alert" status="error" title={t('validationTitle')} collapsible={false}>
      <VStack gap={0.5}>
        {issues.map((issue) => (
          <Text key={issue} type="supporting" color="secondary">
            {message(issue)}
          </Text>
        ))}
      </VStack>
    </Banner>
  );
}
