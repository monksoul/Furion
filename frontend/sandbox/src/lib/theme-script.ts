/**
 * 首屏主题脚本
 *
 * 在样式表加载前读取本地偏好并写入根属性，首帧不能出现主题闪烁。
 * 由 [locale]/layout.tsx 以阻塞内联脚本引入。
 */
export const THEME_INIT_SCRIPT = `(function(){try{var mode=localStorage.getItem('furion.sandbox.theme')||'system';var root=document.documentElement;if(mode==='light'||mode==='dark'){root.setAttribute('data-theme',mode);}else{root.removeAttribute('data-theme');}root.setAttribute('data-astryx-theme','neutral');}catch(error){document.documentElement.setAttribute('data-astryx-theme','neutral');}})();`;
