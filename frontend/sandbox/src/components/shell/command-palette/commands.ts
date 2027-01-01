import { AppWindow, Blocks, Info, LayoutDashboard, LayoutGrid, ServerCog } from 'lucide-react';
import type { SearchableItem } from '@astryxdesign/core/Typeahead';
import { capitalize } from '@/lib/format';
import { PLUGIN_ACTIONS, resolvePluginActions } from '@/lib/plugin-actions';
import type { PluginApp } from '@/lib/apps';
import type { PendingRestart, PluginRow } from '@/lib/api/schemas';

/** 命令条目附加数据 */
export interface CommandData {
  /** 分组名 */
  group: string;
  /** 图标类型 */
  icon: 'navigate' | 'view' | 'app' | 'plugin' | 'act' | 'help';
  /** 副标题 */
  description?: string;
  /** 搜索关键词 */
  keywords: string[];
  /** 选中后执行的动作 */
  run: () => void;
}

/** 命令面板条目 */
export type PaletteCommand = SearchableItem<CommandData>;

/** 命令文案的翻译函数 */
export type CommandTranslate = (key: string) => string;

/** 命令构建所需的权限 */
export interface CommandPermissions {
  /** 查看插件 */
  pluginsView: boolean;
  /** 安装插件 */
  pluginsInstall: boolean;
  /** 启用插件 */
  pluginsEnable: boolean;
  /** 禁用插件 */
  pluginsDisable: boolean;
  /** 重载插件 */
  pluginsReload: boolean;
  /** 卸载插件 */
  pluginsUninstall: boolean;
  /** 升级插件 */
  pluginsUpgrade?: boolean;
  /** 管理受信作者 */
  pluginsTrust?: boolean;
  /** 总管理权限 */
  pluginsManage?: boolean;
  /** 查看配置 */
  settingsView: boolean;
  /** 查看健康 */
  healthView: boolean;
  /** 重启宿主 */
  hostRestart: boolean;
  /** 查看宿主资源 */
  hostView?: boolean;
  /** 查看观测 */
  observabilityView: boolean;
  /** 查看访问管理面 */
  accessView: boolean;
  /** 查看管理审计 */
  auditsView: boolean;
}

/** 命令对应的本地动作 */
export interface CommandActions {
  /** 跳转控制台路径 */
  go: (path: string) => void;
  /** 切换语言 */
  switchLanguage: () => void;
  /** 刷新全部数据 */
  refreshAll: () => void;
  /** 打开快捷键帮助 */
  openShortcuts: () => void;
  /** 打开待处理抽屉 */
  openAttention: () => void;
  /** 打开任务托盘 */
  openTaskTray: () => void;
}

/** 命令构建输入 */
export interface CommandBuildInput {
  /** 命令文案翻译 */
  t: CommandTranslate;
  /** 导航名称翻译 */
  nav: CommandTranslate;
  /** 宿主运行时文案翻译 */
  runtimeT: CommandTranslate;
  /** 当前账号权限 */
  permissions: CommandPermissions;
  /** 当前插件列表 */
  plugins: PluginRow[];
  /** 可打开的应用列表 */
  apps?: readonly PluginApp[];
  /** 应用别名映射 */
  aliases?: Readonly<Record<string, string>>;
  /** 当前选中的插件标识 */
  selectedId: string | null;
  /** 待重启台账 */
  pendingRestarts?: readonly PendingRestart[];
  /** 本地动作 */
  actions: CommandActions;
}

/** 构建命令面板的条目列表 */
export function buildCommands({
  t,
  nav,
  runtimeT,
  permissions,
  plugins,
  apps = [],
  aliases = {},
  selectedId,
  pendingRestarts = [],
  actions,
}: CommandBuildInput): PaletteCommand[] {
  const navigateGroup = t('navigate');
  const viewGroup = t('view');
  const appGroup = t('app');
  const pluginGroup = t('plugin');
  const actGroup = t('act');
  const helpGroup = nav('help');
  const canRuntime = permissions.settingsView || permissions.hostRestart || permissions.hostView === true;
  const list: PaletteCommand[] = [];

  const add = (
    id: string,
    label: string,
    group: string,
    icon: CommandData['icon'],
    keywords: string[],
    run: () => void,
    description?: string,
  ): void => {
    list.push({
      id,
      label,
      auxiliaryData:
        description === undefined ? { group, icon, keywords, run } : { group, icon, keywords, run, description },
    });
  };

  add('go-overview', t('goOverview'), navigateGroup, 'navigate', ['overview', nav('overview')], () =>
    actions.go('overview'),
  );
  if (permissions.pluginsView) {
    add('go-plugins', t('goPlugins'), navigateGroup, 'navigate', ['plugins', nav('plugins')], () =>
      actions.go('plugins'),
    );
  }
  if (canRuntime) {
    add('go-runtime', t('goRuntime'), navigateGroup, 'navigate', ['runtime', nav('runtime')], () =>
      actions.go('runtime'),
    );
  }
  if (permissions.observabilityView) {
    add('go-observe', t('goObserve'), navigateGroup, 'navigate', ['observe', nav('observe')], () =>
      actions.go('observe'),
    );
  }
  if (permissions.pluginsView) {
    add('go-apps', t('goApps'), navigateGroup, 'navigate', ['apps', nav('apps')], () => actions.go('apps'));
  }
  if (permissions.accessView || permissions.auditsView) {
    add('go-access', t('goAccess'), navigateGroup, 'navigate', ['access', nav('access')], () => actions.go('access'));
  }
  add('go-account', t('goAccount'), navigateGroup, 'navigate', ['account', nav('account')], () =>
    actions.go('account'),
  );
  add('go-about', t('goAbout'), navigateGroup, 'navigate', ['about', nav('about')], () => actions.go('about'));

  if (permissions.pluginsView) {
    add(
      'view-plugins-attention',
      t('viewPluginsAttention'),
      viewGroup,
      'view',
      ['attention', 'pending', 'residue'],
      () => actions.go('plugins?view=attention'),
    );
    add(
      'view-plugins-trusted-authors',
      t('viewPluginsTrustedAuthors'),
      viewGroup,
      'view',
      ['trusted', 'authors', 'trust'],
      () => actions.go('plugins?view=trusted-authors'),
    );
    add(
      'view-plugins-sources',
      t('viewPluginsSources'),
      viewGroup,
      'view',
      ['sources', 'feeds', 'feed', 'packages'],
      () => actions.go('plugins?view=sources'),
    );
  }
  if (canRuntime) {
    if (permissions.hostRestart || permissions.pluginsView || permissions.healthView) {
      add('view-runtime-host', t('viewRuntimeHost'), viewGroup, 'view', ['runtime', 'host'], () =>
        actions.go('runtime?view=host'),
      );
    }
    if (permissions.hostView === true) {
      add('view-runtime-monitor', t('viewRuntimeMonitor'), viewGroup, 'view', ['runtime', 'monitor', 'resource'], () =>
        actions.go('runtime?view=monitor'),
      );
      add(
        'view-runtime-composition',
        t('viewRuntimeComposition'),
        viewGroup,
        'view',
        ['runtime', 'composition', 'modules'],
        () => actions.go('runtime?view=composition'),
      );
    }
    if (permissions.settingsView) {
      add('view-runtime-config', t('viewRuntimeConfig'), viewGroup, 'view', ['runtime', 'config', 'settings'], () =>
        actions.go('runtime?view=config'),
      );
    }
  }
  if (permissions.observabilityView) {
    add('view-observe-events', t('viewObserveEvents'), viewGroup, 'view', ['observe', 'events'], () =>
      actions.go('observe?view=events'),
    );
    add('view-observe-logs', t('viewObserveLogs'), viewGroup, 'view', ['observe', 'logs'], () =>
      actions.go('observe?view=logs'),
    );
    add('view-observe-discovery', t('viewObserveDiscovery'), viewGroup, 'view', ['observe', 'discovery'], () =>
      actions.go('observe?view=discovery'),
    );
    add('view-observe-metrics', t('viewObserveMetrics'), viewGroup, 'view', ['observe', 'metrics'], () =>
      actions.go('observe?view=metrics'),
    );
    add('view-observe-watchdog', t('viewObserveWatchdog'), viewGroup, 'view', ['observe', 'watchdog'], () =>
      actions.go('observe?view=watchdog'),
    );
  }
  if (permissions.accessView) {
    add('view-access-users', t('viewAccessUsers'), viewGroup, 'view', ['access', 'users'], () =>
      actions.go('access?view=users'),
    );
    add('view-access-roles', t('viewAccessRoles'), viewGroup, 'view', ['access', 'roles'], () =>
      actions.go('access?view=roles'),
    );
  }
  if (permissions.auditsView) {
    add('view-access-audits', t('viewAccessAudits'), viewGroup, 'view', ['access', 'audits', 'audit'], () =>
      actions.go('access?view=audits'),
    );
  }

  if (permissions.pluginsView) {
    for (const app of apps) {
      const alias = aliases[app.pluginId];
      const label = alias !== undefined && alias.length > 0 ? alias : app.name;
      add(
        'app:' + app.pluginId,
        label,
        appGroup,
        'app',
        [app.pluginId, app.version, app.name, ...(alias !== undefined && alias.length > 0 ? [alias] : [])],
        () => actions.go('apps?app=' + encodeURIComponent(app.pluginId)),
        app.pluginId + ' · ' + app.version,
      );
    }
  }

  if (permissions.pluginsView) {
    for (const plugin of plugins) {
      add(
        'plugin:' + plugin.pluginId,
        plugin.name,
        pluginGroup,
        'plugin',
        [plugin.pluginId, plugin.version],
        () => actions.go('plugins?view=detail&id=' + encodeURIComponent(plugin.pluginId)),
        plugin.pluginId + ' · ' + plugin.version,
      );
    }
  }

  if (permissions.pluginsInstall) {
    add('install-plugin', t('installPlugin'), actGroup, 'act', ['install', 'fpkg'], () =>
      actions.go('plugins?view=install'),
    );
  }
  if (permissions.hostRestart) {
    add('restart-host', runtimeT('restart'), actGroup, 'act', ['restart', 'host'], () =>
      actions.go('runtime?view=host&action=restart'),
    );
  }
  if (permissions.pluginsView || permissions.healthView) {
    add('open-attention', t('openAttention'), actGroup, 'act', ['attention', 'pending'], actions.openAttention);
  }
  if (permissions.pluginsView || permissions.hostRestart) {
    add('open-tasks', t('openTasks'), actGroup, 'act', ['tasks', 'tray'], actions.openTaskTray);
  }
  add('switch-language', t('switchLanguage'), actGroup, 'act', ['language', 'locale'], actions.switchLanguage);
  add('refresh-data', t('refreshData'), actGroup, 'act', ['refresh', 'reload'], actions.refreshAll);

  if (permissions.pluginsView) {
    const selectedPlugin = plugins.find((plugin) => plugin.pluginId === selectedId);
    if (selectedId !== null && selectedPlugin?.source === 'installed') {
      const matrix = resolvePluginActions({
        state: selectedPlugin.state,
        source: selectedPlugin.source,
        system: selectedPlugin.system,
        capabilities: {
          pluginsEnable: permissions.pluginsEnable,
          pluginsDisable: permissions.pluginsDisable,
          pluginsReload: permissions.pluginsReload,
          pluginsUpgrade: permissions.pluginsUpgrade ?? false,
          pluginsUninstall: permissions.pluginsUninstall,
          pluginsTrust: permissions.pluginsTrust ?? false,
          pluginsManage: permissions.pluginsManage ?? false,
        },
        dependents: selectedPlugin.dependents,
        pendingRestart: pendingRestarts.some((entry) => entry.pluginId === selectedId),
      });
      const pluginActions = PLUGIN_ACTIONS.filter((action) => matrix[action].status === 'available');
      for (const action of pluginActions) {
        add(
          'plugin-action:' + action + ':' + selectedId,
          t('pluginAction' + capitalize(action)),
          actGroup,
          'act',
          [selectedId, action],
          () =>
            actions.go(
              action === 'upgrade'
                ? 'plugins?view=upgrade&id=' + encodeURIComponent(selectedId)
                : 'plugins?view=detail&id=' + encodeURIComponent(selectedId) + '&action=' + action,
            ),
          selectedId,
        );
      }
    }
  }

  add('shortcuts', t('shortcuts'), helpGroup, 'help', ['keyboard', 'help'], actions.openShortcuts);

  return list;
}

/** 返回图标类型对应的图标组件 */
export function paletteIcon(kind: CommandData['icon']) {
  switch (kind) {
    case 'navigate':
      return LayoutDashboard;
    case 'view':
      return LayoutGrid;
    case 'app':
      return AppWindow;
    case 'plugin':
      return Blocks;
    case 'act':
      return ServerCog;
    default:
      return Info;
  }
}
