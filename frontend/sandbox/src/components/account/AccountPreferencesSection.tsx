'use client';

import { useTranslations } from 'next-intl';
import { Grid } from '@astryxdesign/core/Grid';
import { Selector } from '@astryxdesign/core/Selector';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { PageSection } from '@/components/common/PageSection';
import { usePreferences, type Density, type ThemeMode } from '@/stores/preferences';
import { switchLocale } from '@/lib/locale-switch';

/** 偏好区块属性 */
export interface AccountPreferencesSectionProps {
  /** 当前语言 */
  locale: string;
}

/** 判断选择值是否为颜色模式 */
function isThemeMode(value: string): value is ThemeMode {
  return value === 'light' || value === 'dark' || value === 'system';
}

/** 判断选择值是否为表格密度 */
function isDensity(value: string): value is Density {
  return value === 'compact' || value === 'balanced' || value === 'spacious';
}

/** 界面偏好区块 */
export function AccountPreferencesSection({ locale }: AccountPreferencesSectionProps) {
  const t = useTranslations('account');
  const commandBarT = useTranslations('commandBar');
  const theme = usePreferences((state) => state.theme);
  const density = usePreferences((state) => state.density);
  const setTheme = usePreferences((state) => state.setTheme);
  const setDensity = usePreferences((state) => state.setDensity);

  return (
    <PageSection title={t('preferences')} description={t('preferencesDescription')}>
      <VStack gap={4}>
        <Grid columns={{ minWidth: 180, max: 3, repeat: 'fit' }} gap={4}>
          <Selector
            label={commandBarT('theme')}
            presentation="adaptive"
            options={[
              { value: 'system', label: commandBarT('themeSystem') },
              { value: 'light', label: commandBarT('themeLight') },
              { value: 'dark', label: commandBarT('themeDark') },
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
              { value: 'spacious', label: t('densitySpacious') },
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
              { value: 'en', label: commandBarT('languageEn') },
            ]}
            value={locale}
            onChange={(value) => {
              if (value !== locale) switchLocale(locale, value);
            }}
          />
        </Grid>
        <Text type="supporting" color="secondary">
          {t('preferencesScope')}
        </Text>
      </VStack>
    </PageSection>
  );
}
