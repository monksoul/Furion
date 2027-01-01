'use client';

import { useEffect, useRef, useState } from 'react';
import { useTranslations } from 'next-intl';
import { ArrowDown, ArrowUp, LayoutList, Plus, Trash2 } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { Divider } from '@astryxdesign/core/Divider';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { HStack } from '@astryxdesign/core/HStack';
import { Heading } from '@astryxdesign/core/Heading';
import { Icon } from '@astryxdesign/core/Icon';
import { IconButton } from '@astryxdesign/core/IconButton';
import { Selector } from '@astryxdesign/core/Selector';
import { SideNav, SideNavItem, SideNavSection } from '@astryxdesign/core/SideNav';
import { Tab, TabList } from '@astryxdesign/core/TabList';
import { StackItem } from '@astryxdesign/core/Stack';
import { useMediaQuery } from '@astryxdesign/core/hooks';
import { DEFAULT_WIDTH_BREAKPOINTS } from '@astryxdesign/core/theme';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { VStack } from '@astryxdesign/core/VStack';
import { AppDialog } from '@/components/common/AppDialog';
import { ErrorState } from '@/components/common/ErrorState';
import { AppSettingsIssues } from '@/components/apps/AppSettingsIssues';
import type { AppMenuGroup, AppSettings } from '@/lib/api/schemas';
import type { PluginApp } from '@/lib/apps';
import {
  MAX_APP_SETTINGS_GROUPS,
  MAX_APP_SETTINGS_GROUP_NAME_LENGTH,
  validateAppSettings,
} from '@/lib/apps-settings-validation';

/** 设置分类的取值 */
type SettingsCategory = 'menu';

/** 未归组的分组值 */
const UNGROUPED = '';

/** 应用设置对话框属性 */
export interface AppsSettingsDialogProps {
  /** 是否打开 */
  isOpen: boolean;
  /** 关闭回调 */
  onOpenChange: (open: boolean) => void;
  /** 全部可用应用 */
  apps: readonly PluginApp[];
  /** 当前生效的设置 */
  settings: AppSettings;
  /** 是否正在保存 */
  isSaving: boolean;
  /** 保存失败的原因 */
  error: unknown;
  /** 保存一份设置 */
  onSave: (next: AppSettings) => Promise<unknown>;
}

/** 菜单分组编辑器属性 */
interface MenuGroupEditorProps {
  /** 分组下标 */
  index: number;
  /** 分组总数 */
  total: number;
  /** 当前分组 */
  group: AppMenuGroup;
  /** 全部应用 */
  apps: readonly PluginApp[];
  /** 改名回调 */
  onRename: (name: string) => void;
  /** 删除回调 */
  onDelete: () => void;
  /** 上移回调 */
  onMoveUp: () => void;
  /** 下移回调 */
  onMoveDown: () => void;
  /** 插件移出分组回调 */
  onRemovePlugin: (pluginId: string) => void;
  /** 插件在本分组内上移回调 */
  onMovePluginUp: (pluginId: string) => void;
  /** 插件在本分组内下移回调 */
  onMovePluginDown: (pluginId: string) => void;
}

/** 把清单里的一段挪到相邻位置 */
function moveItem<T>(items: readonly T[], index: number, delta: number): T[] {
  const target = index + delta;
  if (target < 0 || target >= items.length) return [...items];
  const next = [...items];
  const moved = next[index] as T;
  next.splice(index, 1);
  next.splice(target, 0, moved);
  return next;
}

/** 单个菜单分组编辑器 */
function MenuGroupEditor({
  index,
  total,
  group,
  apps,
  onRename,
  onDelete,
  onMoveUp,
  onMoveDown,
  onRemovePlugin,
  onMovePluginUp,
  onMovePluginDown,
}: MenuGroupEditorProps) {
  const t = useTranslations('apps.settings');
  const byId = new Map(apps.map((app) => [app.pluginId, app]));
  const members = group.pluginIds.map((id) => byId.get(id)).filter((app): app is PluginApp => app !== undefined);

  return (
    <VStack gap={2} width="100%">
      <HStack gap={2} vAlign="end" justify="between" wrap="wrap" width="100%">
        <StackItem size="fill">
          <TextInput label={t('groupName')} value={group.name} onChange={onRename} width="100%" />
        </StackItem>
        <HStack gap={1} vAlign="center">
          <IconButton
            label={t('moveUpFor', { name: group.name })}
            tooltip={t('moveUpFor', { name: group.name })}
            icon={<Icon icon={ArrowUp} size="sm" />}
            variant="ghost"
            size="sm"
            isDisabled={index === 0}
            onClick={onMoveUp}
          />
          <IconButton
            label={t('moveDownFor', { name: group.name })}
            tooltip={t('moveDownFor', { name: group.name })}
            icon={<Icon icon={ArrowDown} size="sm" />}
            variant="ghost"
            size="sm"
            isDisabled={index === total - 1}
            onClick={onMoveDown}
          />
          <IconButton
            label={t('deleteGroupFor', { name: group.name })}
            tooltip={t('deleteGroupFor', { name: group.name })}
            icon={<Icon icon={Trash2} size="sm" />}
            variant="ghost"
            size="sm"
            onClick={onDelete}
          />
        </HStack>
      </HStack>
      {members.length === 0 ? (
        <Text type="supporting" color="secondary">
          {t('emptyGroup')}
        </Text>
      ) : (
        <VStack gap={1} width="100%">
          {members.map((app, memberIndex) => (
            <HStack key={app.pluginId} gap={2} vAlign="center" justify="between" width="100%" wrap="wrap">
              <Text maxLines={1}>{app.name}</Text>
              <HStack gap={1} vAlign="center">
                <IconButton
                  label={t('moveUpFor', { name: app.name })}
                  tooltip={t('moveUpFor', { name: app.name })}
                  icon={<Icon icon={ArrowUp} size="sm" />}
                  variant="ghost"
                  size="sm"
                  isDisabled={memberIndex === 0}
                  onClick={() => onMovePluginUp(app.pluginId)}
                />
                <IconButton
                  label={t('moveDownFor', { name: app.name })}
                  tooltip={t('moveDownFor', { name: app.name })}
                  icon={<Icon icon={ArrowDown} size="sm" />}
                  variant="ghost"
                  size="sm"
                  isDisabled={memberIndex === members.length - 1}
                  onClick={() => onMovePluginDown(app.pluginId)}
                />
                <Button
                  label={t('removeFromGroup')}
                  variant="ghost"
                  size="sm"
                  onClick={() => onRemovePlugin(app.pluginId)}
                />
              </HStack>
            </HStack>
          ))}
        </VStack>
      )}
      <Divider />
    </VStack>
  );
}

/** 应用设置对话框 */
export function AppsSettingsDialog({
  isOpen,
  onOpenChange,
  apps,
  settings,
  isSaving,
  error,
  onSave,
}: AppsSettingsDialogProps) {
  const t = useTranslations('apps.settings');
  const common = useTranslations('common');
  const [category, setCategory] = useState<SettingsCategory>('menu');
  const [draft, setDraft] = useState<AppSettings>(settings);
  const [newGroupName, setNewGroupName] = useState('');
  const [isAddingGroup, setIsAddingGroup] = useState(false);
  const isNarrow = useMediaQuery(`(max-width: ${DEFAULT_WIDTH_BREAKPOINTS.md}px)`, true);

  const syncedSettings = useRef<string | null>(null);
  useEffect(() => {
    if (!isOpen) {
      syncedSettings.current = null;
      return;
    }
    const settingsKey = JSON.stringify(settings);
    if (syncedSettings.current === null) {
      syncedSettings.current = settingsKey;
      setDraft(settings);
      setNewGroupName('');
      setIsAddingGroup(false);
      return;
    }
    if (settingsKey !== syncedSettings.current && JSON.stringify(draft) === syncedSettings.current) {
      syncedSettings.current = settingsKey;
      setDraft(settings);
    }
  }, [draft, isOpen, settings]);

  const groupOptions = [
    { value: UNGROUPED, label: t('ungrouped') },
    ...draft.groups.map((group, index) => ({ value: String(index), label: group.name })),
  ];
  const groupOf = (pluginId: string): string => {
    const index = draft.groups.findIndex((group) => group.pluginIds.includes(pluginId));
    return index < 0 ? UNGROUPED : String(index);
  };
  const groupedIds = new Set(draft.groups.flatMap((group) => group.pluginIds));
  const ungroupedIds = [
    ...draft.ungroupedPluginIds.filter((id) => !groupedIds.has(id) && apps.some((app) => app.pluginId === id)),
    ...apps.map((app) => app.pluginId).filter((id) => !groupedIds.has(id) && !draft.ungroupedPluginIds.includes(id)),
  ];
  const displayIds = [...ungroupedIds, ...apps.map((app) => app.pluginId).filter((id) => groupedIds.has(id))];
  const groupsToSave = draft.groups.filter((group) => group.pluginIds.length > 0);
  const issues = validateAppSettings({
    pinnedPluginIds: draft.pinnedPluginIds,
    groups: groupsToSave,
    ungroupedPluginIds: ungroupedIds,
    aliases: draft.aliases,
  });
  const groupLimitReached = groupsToSave.length >= MAX_APP_SETTINGS_GROUPS;

  const assign = (pluginId: string, target: string): void => {
    const stripped = draft.groups.map((group) => ({
      ...group,
      pluginIds: group.pluginIds.filter((id) => id !== pluginId),
    }));
    if (target === UNGROUPED) {
      setDraft({ ...draft, groups: stripped, ungroupedPluginIds: ungroupedIds.filter((id) => id !== pluginId) });
      return;
    }
    const index = Number(target);
    if (!Number.isInteger(index) || stripped[index] === undefined) return;
    const groups = stripped.map((group, position) =>
      position === index ? { ...group, pluginIds: [...group.pluginIds, pluginId] } : group,
    );
    setDraft({ ...draft, groups, ungroupedPluginIds: ungroupedIds.filter((id) => id !== pluginId) });
  };

  const renameAlias = (pluginId: string, alias: string): void => {
    const aliases = { ...draft.aliases };
    if (alias.trim().length === 0) {
      delete aliases[pluginId];
    } else {
      aliases[pluginId] = alias;
    }
    setDraft({ ...draft, aliases });
  };

  const moveUngrouped = (pluginId: string, delta: number): void => {
    const next = moveItem(ungroupedIds, ungroupedIds.indexOf(pluginId), delta);
    setDraft({ ...draft, ungroupedPluginIds: next });
  };

  const addGroup = (): void => {
    if (groupLimitReached) return;
    const name = newGroupName.trim();
    if (name.length === 0 || name.length > MAX_APP_SETTINGS_GROUP_NAME_LENGTH) return;
    setDraft({ ...draft, groups: [...draft.groups, { name, pluginIds: [] }] });
    setNewGroupName('');
    setIsAddingGroup(false);
  };

  const submit = async (): Promise<void> => {
    if (issues.length > 0) return;
    try {
      await onSave({
        pinnedPluginIds: draft.pinnedPluginIds,
        groups: groupsToSave,
        ungroupedPluginIds: ungroupedIds,
        aliases: draft.aliases,
      });
      onOpenChange(false);
    } catch {
      return;
    }
  };

  return (
    <AppDialog
      isOpen={isOpen}
      onOpenChange={onOpenChange}
      title={t('title')}
      subtitle={t('description')}
      size="settings"
      footer={
        <HStack gap={2} justify="end" wrap="wrap">
          <Button label={common('cancel')} variant="secondary" onClick={() => onOpenChange(false)} />
          <Button
            label={t('save')}
            variant="primary"
            isLoading={isSaving}
            isDisabled={isSaving || issues.length > 0}
            onClick={() => void submit()}
          />
        </HStack>
      }
    >
      <HStack gap={4} vAlign="start" width="100%" wrap={isNarrow ? 'wrap' : 'nowrap'}>
        {isNarrow ? (
          <TabList value={category} onChange={(value: string) => setCategory(value as SettingsCategory)}>
            <Tab value="menu" label={t('categoryMenu')} />
          </TabList>
        ) : (
          <>
            <SideNav aria-label={t('categoriesLabel')} resizable={{ defaultWidth: 180, minWidth: 160, maxWidth: 220 }}>
              <SideNavSection title={t('categoryGroupWorkspace')}>
                <SideNavItem
                  label={t('categoryMenu')}
                  icon={<Icon icon={LayoutList} size="sm" color="primary" />}
                  isSelected={category === 'menu'}
                  onClick={() => setCategory('menu')}
                />
              </SideNavSection>
            </SideNav>
            <Divider orientation="vertical" />
          </>
        )}
        <StackItem size="fill">
          <VStack gap={4} width="100%">
            <VStack gap={3} width="100%">
              <HStack gap={2} vAlign="start" justify="between" width="100%">
                <VStack gap={1}>
                  <Heading level={3}>{t('groupsTitle')}</Heading>
                  <Text type="supporting" color="secondary">
                    {t('groupsDescription')}
                  </Text>
                </VStack>
                <Button
                  label={t('addGroup')}
                  variant="secondary"
                  size="sm"
                  icon={<Icon icon={Plus} size="sm" />}
                  isDisabled={groupLimitReached}
                  onClick={() => setIsAddingGroup(true)}
                />
              </HStack>
              {groupLimitReached ? (
                <Text type="supporting" color="secondary">
                  {t('groupLimitReached', { limit: MAX_APP_SETTINGS_GROUPS })}
                </Text>
              ) : null}

              {draft.groups.length === 0 && !isAddingGroup ? (
                <EmptyState title={t('noGroupsTitle')} description={t('noGroupsDescription')} isCompact />
              ) : (
                draft.groups.map((group, index) => (
                  <MenuGroupEditor
                    key={index}
                    index={index}
                    total={draft.groups.length}
                    group={group}
                    apps={apps}
                    onRename={(name) =>
                      setDraft({
                        ...draft,
                        groups: draft.groups.map((item, position) => (position === index ? { ...item, name } : item)),
                      })
                    }
                    onDelete={() =>
                      setDraft({ ...draft, groups: draft.groups.filter((_, position) => position !== index) })
                    }
                    onMoveUp={() => setDraft({ ...draft, groups: moveItem(draft.groups, index, -1) })}
                    onMoveDown={() => setDraft({ ...draft, groups: moveItem(draft.groups, index, 1) })}
                    onRemovePlugin={(pluginId) => assign(pluginId, UNGROUPED)}
                    onMovePluginUp={(pluginId) =>
                      setDraft({
                        ...draft,
                        groups: draft.groups.map((item, position) =>
                          position === index
                            ? { ...item, pluginIds: moveItem(item.pluginIds, item.pluginIds.indexOf(pluginId), -1) }
                            : item,
                        ),
                      })
                    }
                    onMovePluginDown={(pluginId) =>
                      setDraft({
                        ...draft,
                        groups: draft.groups.map((item, position) =>
                          position === index
                            ? { ...item, pluginIds: moveItem(item.pluginIds, item.pluginIds.indexOf(pluginId), 1) }
                            : item,
                        ),
                      })
                    }
                  />
                ))
              )}

              {isAddingGroup ? (
                <HStack gap={2} vAlign="end" width="100%">
                  <StackItem size="fill">
                    <TextInput
                      label={t('newGroupName')}
                      value={newGroupName}
                      onChange={setNewGroupName}
                      placeholder={t('newGroupPlaceholder')}
                      onEnter={addGroup}
                      hasAutoFocus
                      width="100%"
                    />
                  </StackItem>
                  <Button
                    label={common('confirm')}
                    variant="primary"
                    isDisabled={
                      newGroupName.trim().length === 0 ||
                      newGroupName.trim().length > MAX_APP_SETTINGS_GROUP_NAME_LENGTH ||
                      groupLimitReached
                    }
                    onClick={addGroup}
                  />
                  <Button label={common('cancel')} variant="ghost" onClick={() => setIsAddingGroup(false)} />
                </HStack>
              ) : null}
            </VStack>

            <Divider />

            <VStack gap={2} width="100%">
              <VStack gap={1} width="100%">
                <Heading level={3}>{t('assignmentTitle')}</Heading>
                <Text type="supporting" color="secondary">
                  {t('assignmentDescription')}
                </Text>
              </VStack>
              {displayIds.map((pluginId) => {
                const app = apps.find((item) => item.pluginId === pluginId);
                if (app === undefined) return null;
                const alias = draft.aliases[app.pluginId] ?? '';
                const position = ungroupedIds.indexOf(app.pluginId);
                const isUngrouped = position >= 0;
                return (
                  <HStack key={app.pluginId} gap={2} vAlign="end" width="100%">
                    <StackItem size="fill">
                      <TextInput
                        label={t('aliasFor', { name: app.name })}
                        value={alias}
                        placeholder={app.name}
                        onChange={(value) => renameAlias(app.pluginId, value)}
                        width="100%"
                      />
                    </StackItem>
                    <HStack gap={1} vAlign="center">
                      <Selector
                        label={t('groupFor', { name: app.name })}
                        isLabelHidden
                        options={groupOptions}
                        value={groupOf(app.pluginId)}
                        onChange={(value: string | null) => assign(app.pluginId, value ?? UNGROUPED)}
                        width={160}
                      />
                      <IconButton
                        label={t('moveUpFor', { name: app.name })}
                        tooltip={t('moveUpFor', { name: app.name })}
                        icon={<Icon icon={ArrowUp} size="sm" />}
                        variant="ghost"
                        size="sm"
                        isDisabled={!isUngrouped || position === 0}
                        onClick={() => moveUngrouped(app.pluginId, -1)}
                      />
                      <IconButton
                        label={t('moveDownFor', { name: app.name })}
                        tooltip={t('moveDownFor', { name: app.name })}
                        icon={<Icon icon={ArrowDown} size="sm" />}
                        variant="ghost"
                        size="sm"
                        isDisabled={!isUngrouped || position === ungroupedIds.length - 1}
                        onClick={() => moveUngrouped(app.pluginId, 1)}
                      />
                    </HStack>
                  </HStack>
                );
              })}
              {apps.length === 0 ? (
                <Text type="supporting" color="secondary">
                  {t('noApps')}
                </Text>
              ) : null}
            </VStack>

            <AppSettingsIssues issues={issues} />
            {error !== null && error !== undefined ? <ErrorState error={error} compact /> : null}
          </VStack>
        </StackItem>
      </HStack>
    </AppDialog>
  );
}
