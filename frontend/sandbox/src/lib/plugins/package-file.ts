import { z } from 'zod';

/** 插件包扩展名。 */
export const PACKAGE_EXTENSION = '.fpkg';

/**
 * 上传安装或升级时选择的插件包
 *
 * 选文件阶段拦下两件可判定的事：没有选文件，扩展名不是 `.fpkg`。
 * 包体大小由宿主配置决定，前端不写死上限，超限由服务端 413 映射为「文件过大」。
 */
export const PackageFileSchema = z
  .custom<File>((value) => typeof File !== 'undefined' && value instanceof File, 'validation.packageRequired')
  .refine((file) => file.name.toLowerCase().endsWith(PACKAGE_EXTENSION), 'validation.packageExtension');
