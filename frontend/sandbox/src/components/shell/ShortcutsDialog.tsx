'use client';

import { useTranslations } from 'next-intl';
import { List, ListItem } from '@astryxdesign/core/List';
import { VStack } from '@astryxdesign/core/VStack';
import { HStack } from '@astryxdesign/core/HStack';
import { Text } from '@astryxdesign/core/Text';
import { Kbd } from '@astryxdesign/core/Kbd';
import { AppDialog } from '@/components/common/AppDialog';
import { allowsNavigationShortcut, NAVIGATION_SHORTCUTS } from '@/lib/shortcuts';
import { useSession } from '@/stores/session';
import { useUi } from '@/stores/ui';

/** 全局快捷键条目 */
const GLOBAL_SHORTCUTS = [
  ['palette', ['mod+k']],
  ['search', ['/']],
  ['help', ['?']],
  ['close', ['escape']],
] as const;

/** 键盘快捷键参考对话框 */
export function ShortcutsDialog() {
  const t = useTranslations('shortcuts');
  const open = useUi((state) => state.shortcutsOpen);
  const setOpen = useUi((state) => state.setShortcutsOpen);
  const account = useSession((state) => state.account);
  const navigation = NAVIGATION_SHORTCUTS.filter((shortcut) =>
    allowsNavigationShortcut(account?.capabilities, shortcut),
  );
  return (
    <AppDialog isOpen={open} onOpenChange={setOpen} title={t('title')} subtitle={t('subtitle')} size="form">
      <VStack gap={5}>
        <VStack gap={2}>
          <Text type="label" weight="semibold">
            {t('global')}
          </Text>
          <List hasDividers edge="flush">
            {GLOBAL_SHORTCUTS.map(([key, keys]) => (
              <ShortcutRow key={key} label={t(key)} keys={keys} thenLabel={t('then')} />
            ))}
          </List>
        </VStack>
        <VStack gap={2}>
          <Text type="label" weight="semibold">
            {t('navigation')}
          </Text>
          <List hasDividers edge="flush">
            {navigation.map((shortcut) => (
              <ShortcutRow
                key={shortcut.key}
                label={t(shortcut.key)}
                keys={['g', shortcut.letter]}
                thenLabel={t('then')}
              />
            ))}
          </List>
          <Text type="supporting" color="secondary">
            {t('chordHint')}
          </Text>
        </VStack>
      </VStack>
    </AppDialog>
  );
}

/** 快捷键行属性 */
interface ShortcutRowProps {
  /** 动作名称 */
  label: string;
  /** 按键序列 */
  keys: readonly string[];
  /** 组合键之间的连接词 */
  thenLabel: string;
}

/** 单条快捷键 */
function ShortcutRow({ label, keys, thenLabel }: ShortcutRowProps) {
  return (
    <ListItem
      label={label}
      endContent={
        <HStack gap={1} vAlign="center">
          {keys.map((value, index) => (
            <HStack key={value + index} gap={1} vAlign="center">
              {index > 0 ? (
                <Text type="supporting" color="secondary">
                  {thenLabel}
                </Text>
              ) : null}
              <Kbd keys={value} />
            </HStack>
          ))}
        </HStack>
      }
    />
  );
}
