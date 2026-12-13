import { UMB_WORKSPACE_CONDITION_ALIAS } from '@umbraco-cms/backoffice/workspace';
import { UMB_WORKSPACE_CONTENT_TYPE_ALIAS_CONDITION_ALIAS } from '@umbraco-cms/backoffice/content-type';
import { PAGESPEED_OPTIMIZER_IMAGE_OPTIMIZATION_ENABLED_CONDITION_ALIAS } from '../../conditions/image-optimization-enabled/constants';

/**
 * Media items of type Image, while image optimization is enabled. Shared by the workspace context and the
 * view so the context exists exactly when the tab can.
 */
export const MEDIA_EXCEPTION_CONDITIONS: Array<UmbExtensionConditionConfig> = [
  {
    alias: UMB_WORKSPACE_CONDITION_ALIAS,
    match: 'Umb.Workspace.Media',
  },
  {
    alias: UMB_WORKSPACE_CONTENT_TYPE_ALIAS_CONDITION_ALIAS,
    match: 'Image',
  },
  {
    alias: PAGESPEED_OPTIMIZER_IMAGE_OPTIMIZATION_ENABLED_CONDITION_ALIAS,
  },
];

const workspaceContext: UmbExtensionManifest = {
  type: 'workspaceContext',
  alias: 'pagespeedoptimizer.workspaceContext.mediaException',
  name: 'PagespeedOptimizer Media Exception Workspace Context',
  api: () => import('./context.ts'),
  conditions: MEDIA_EXCEPTION_CONDITIONS,
};

const workspaceView : UmbExtensionManifest  = {
  type: 'workspaceView',
  name: 'PagespeedOptimizer Media Exception Workspace View',
  alias: 'pagespeedoptimizer.workspaceView.mediaException',
  element: () => import('./element.ts'),
  // Views sort by descending weight; Media's built-in Details tab is 200 and Info tab is 100,
  // so 150 places this view directly after Details.
  weight: 150,
  meta: {
  label: 'Pagespeed Optimizer',
  pathname: 'pagespeed-optimizer',
  icon: 'icon-scan',
  },
  conditions: MEDIA_EXCEPTION_CONDITIONS,
}

export const manifests = [workspaceContext, workspaceView];
