'use client';

import { useTranslations } from 'next-intl';
import { Card } from '@astryxdesign/core/Card';
import { Grid } from '@astryxdesign/core/Grid';
import { Heading } from '@astryxdesign/core/Heading';
import { Selector } from '@astryxdesign/core/Selector';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { usePreferences, type Density, type ThemeMode } from '@/stores/preferences';
import { switchLocale } from '@/lib/locale-switch';

/** 偏好卡属性。 */
export interface AccountPreferencesCardProps {
  /** 当前语言，用于语言选择项的选中值与切换。 */
  locale: string;
}

/** 判断选择值是否为颜色模式。 */
function isThemeMode(value: string): value is ThemeMode {
  return value === 'light' || value === 'dark' || value === 'system';
}

/** 判断选择值是否为表格密度。 */
function isDensity(value: string): value is Density {
  return value === 'compact' || value === 'balanced' || value === 'spacious';
}

/**
 * 界面偏好卡
 *
 * 主题、表格密度与语言都即时写入本地存储，没有请求四态；存储不可用时只丢跨会话记忆，
 * 本次操作仍生效。语言切换会整页导航，并保留当前路径与查询串。
 */
export function AccountPreferencesCard({ locale }: AccountPreferencesCardProps) {
  const t = useTranslations('account');
  const commandBarT = useTranslations('commandBar');
  const theme = usePreferences((state) => state.theme);
  const density = usePreferences((state) => state.density);
  const setTheme = usePreferences((state) => state.setTheme);
  const setDensity = usePreferences((state) => state.setDensity);

  return (
    <Card padding={5}>
      <VStack gap={4}>
        <VStack gap={1}>
          <Heading level={2}>{t('preferences')}</Heading>
          <Text type="supporting" color="secondary">{t('preferencesDescription')}</Text>
        </VStack>
        <Grid columns={{ minWidth: 200, max: 3, repeat: 'fit' }} gap={4}>
          <Selector
            label={commandBarT('theme')}
            presentation="adaptive"
            options={[
              { value: 'system', label: commandBarT('themeSystem') },
              { value: 'light', label: commandBarT('themeLight') },
              { value: 'dark', label: commandBarT('themeDark') }
            ]}
            value={theme}
            onChange={(value) => {
              if (isThemeMode(value)) setTheme(value);
            }}
          />
          <Selector
            label={t('density')}
            presentation="adaptive"
            options={[
              { value: 'compact', label: t('densityCompact') },
              { value: 'balanced', label: t('densityBalanced') },
              { value: 'spacious', label: t('densitySpacious') }
            ]}
            value={density}
            onChange={(value) => {
              if (isDensity(value)) setDensity(value);
            }}
          />
          <Selector
            label={commandBarT('language')}
            presentation="adaptive"
            options={[
              { value: 'zh-CN', label: commandBarT('languageZh') },
              { value: 'en', label: commandBarT('languageEn') }
            ]}
            value={locale}
            onChange={(value) => {
              if (value !== locale) switchLocale(locale, value);
            }}
          />
        </Grid>
        <Text type="supporting" color="secondary">{t('preferencesScope')}</Text>
      </VStack>
    </Card>
  );
}
