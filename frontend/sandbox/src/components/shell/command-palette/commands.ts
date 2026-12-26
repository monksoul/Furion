import { Blocks, Info, LayoutDashboard, ServerCog } from 'lucide-react';
import type { SearchableItem } from '@astryxdesign/core/Typeahead';
import { capitalize } from '@/lib/format';
import { PLUGIN_ACTIONS, resolvePluginActions } from '@/lib/plugin-actions';
import type { PendingRestart, PluginRow } from '@/lib/api/schemas';

/** 命令条目附加数据 */
export interface CommandData {
  /** 分组名 */
  group: string;
  /** 图标类型 */
  icon: 'navigate' | 'inspect' | 'act' | 'help';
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
  /** 重启宿主 */
  hostRestart: boolean;
  /** 查看宿主资源 */
  hostView?: boolean;
  /** 查看观测 */
  observabilityView: boolean;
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
  selectedId,
  pendingRestarts = [],
  actions,
}: CommandBuildInput): PaletteCommand[] {
  const navigateGroup = t('navigate');
  const inspectGroup = t('inspect');
  const actGroup = t('act');
  const helpGroup = nav('help');
  const list: PaletteCommand[] = [
    {
      id: 'go-overview',
      label: t('goOverview'),
      auxiliaryData: {
        group: navigateGroup,
        icon: 'navigate',
        keywords: ['overview', nav('overview')],
        run: () => actions.go('overview'),
      },
    },
    {
      id: 'go-account',
      label: t('goAccount'),
      auxiliaryData: {
        group: navigateGroup,
        icon: 'navigate',
        keywords: ['account', nav('account')],
        run: () => actions.go('account'),
      },
    },
    {
      id: 'go-about',
      label: t('goAbout'),
      auxiliaryData: {
        group: navigateGroup,
        icon: 'navigate',
        keywords: ['about', nav('about')],
        run: () => actions.go('about'),
      },
    },
  ];

  if (permissions.pluginsView) {
    list.push({
      id: 'go-plugins',
      label: t('goPlugins'),
      auxiliaryData: {
        group: navigateGroup,
        icon: 'navigate',
        keywords: ['plugins', nav('plugins')],
        run: () => actions.go('plugins'),
      },
    });
  }
  if (permissions.settingsView || permissions.hostRestart || permissions.hostView === true) {
    list.push({
      id: 'go-runtime',
      label: t('goRuntime'),
      auxiliaryData: {
        group: navigateGroup,
        icon: 'navigate',
        keywords: ['runtime', nav('runtime')],
        run: () => actions.go('runtime'),
      },
    });
  }
  if (permissions.observabilityView) {
    list.push({
      id: 'go-observe',
      label: t('goObserve'),
      auxiliaryData: {
        group: navigateGroup,
        icon: 'navigate',
        keywords: ['observe', nav('observe')],
        run: () => actions.go('observe'),
      },
    });
  }

  if (permissions.pluginsView) {
    for (const plugin of plugins) {
      list.push({
        id: 'plugin:' + plugin.pluginId,
        label: plugin.name,
        auxiliaryData: {
          group: inspectGroup,
          icon: 'inspect',
          description: plugin.pluginId + ' · ' + plugin.version,
          keywords: [plugin.pluginId, plugin.version],
          run: () => actions.go('plugins?view=detail&id=' + encodeURIComponent(plugin.pluginId)),
        },
      });
    }
  }

  if (permissions.pluginsInstall) {
    list.push({
      id: 'install-plugin',
      label: t('installPlugin'),
      auxiliaryData: {
        group: actGroup,
        icon: 'act',
        keywords: ['install', 'fpkg'],
        run: () => actions.go('plugins?view=install'),
      },
    });
  }
  if (permissions.hostRestart) {
    list.push({
      id: 'restart-host',
      label: runtimeT('restart'),
      auxiliaryData: {
        group: actGroup,
        icon: 'act',
        keywords: ['restart', 'host'],
        run: () => actions.go('runtime?view=host&action=restart'),
      },
    });
  }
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
        list.push({
          id: 'plugin-action:' + action + ':' + selectedId,
          label: t('pluginAction' + capitalize(action)),
          auxiliaryData: {
            group: actGroup,
            icon: 'act',
            description: selectedId,
            keywords: [selectedId, action],
            run: () =>
              actions.go(
                action === 'upgrade'
                  ? 'plugins?view=upgrade&id=' + encodeURIComponent(selectedId)
                  : 'plugins?view=detail&id=' + encodeURIComponent(selectedId) + '&action=' + action,
              ),
          },
        });
      }
    }
  }

  list.push({
    id: 'switch-language',
    label: t('switchLanguage'),
    auxiliaryData: {
      group: actGroup,
      icon: 'act',
      keywords: ['language', 'locale'],
      run: actions.switchLanguage,
    },
  });
  list.push({
    id: 'refresh-data',
    label: t('refreshData'),
    auxiliaryData: { group: actGroup, icon: 'act', keywords: ['refresh', 'reload'], run: actions.refreshAll },
  });
  list.push({
    id: 'shortcuts',
    label: t('shortcuts'),
    auxiliaryData: { group: helpGroup, icon: 'help', keywords: ['keyboard', 'help'], run: actions.openShortcuts },
  });

  return list;
}

/** 返回图标类型对应的图标组件 */
export function paletteIcon(kind: CommandData['icon']) {
  switch (kind) {
    case 'navigate':
      return LayoutDashboard;
    case 'inspect':
      return Blocks;
    case 'act':
      return ServerCog;
    default:
      return Info;
  }
}
