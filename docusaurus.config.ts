import { themes as prismThemes } from 'prism-react-renderer';
import type { Config } from '@docusaurus/types';
import type * as Preset from '@docusaurus/preset-classic';

const repository = 'https://github.com/MarcelRoozekrans/MagicLink.NET';
const nuget = 'https://www.nuget.org/packages?q=MagicLink.NET';

const config: Config = {
  title: 'MagicLink',
  tagline:
    'A small identity provider for .NET that signs people in with a link or a short code sent by email, and speaks OpenID Connect to everything else',
  // A copy of assets/brand/favicon.ico.
  favicon: 'img/favicon.ico',

  // url and baseUrl decide the absolute links the built site emits; organizationName and projectName name the
  // repository it deploys from. All four have to agree, or the site builds clean and links off-site.
  url: 'https://marcelroozekrans.github.io',
  baseUrl: '/MagicLink.NET/',
  organizationName: 'MarcelRoozekrans',
  projectName: 'MagicLink.NET',
  trailingSlash: false,

  onBrokenLinks: 'throw',
  i18n: { defaultLocale: 'en', locales: ['en'] },

  markdown: { format: 'detect' },

  presets: [
    [
      'classic',
      {
        docs: {
          path: 'docs',
          routeBasePath: '/',
          sidebarPath: './sidebars.ts',
          editUrl: `${repository}/edit/main/`,
          // The guide is docs/*.md. The rest of docs/ is the project's own record: the specs and the architecture
          // decisions, the planning files, the old design and implementation plans (superpowers) and the logo's
          // construction record (design). They stay readable in the repository and are not published; the guide links
          // to them on GitHub.
          exclude: [
            '**/README.md',
            '**/specs/**',
            '**/adr/**',
            '**/planning/**',
            '**/superpowers/**',
            '**/design/**',
          ],
        },
        blog: false,
        theme: { customCss: './src/css/custom.css' },
      } satisfies Preset.Options,
    ],
  ],

  themeConfig: {
    navbar: {
      title: 'MagicLink',
      // Copies of assets/brand/logo-mark.svg with the colour filled in. The master paints in currentColor, which an
      // <img> has no colour for, so each theme gets its own copy: indigo #4F46E5 on light, #A5B4FC on dark.
      logo: { alt: 'MagicLink', src: 'img/logo.svg', srcDark: 'img/logo-dark.svg' },
      items: [
        { type: 'docSidebar', sidebarId: 'guideSidebar', position: 'left', label: 'Guide' },
        { href: nuget, label: 'NuGet', position: 'right' },
        { href: repository, label: 'GitHub', position: 'right' },
      ],
    },
    footer: {
      style: 'dark',
      links: [
        {
          title: 'Guide',
          items: [
            { label: 'Getting started', to: '/' },
            { label: 'Running the container image', to: '/container-image' },
            { label: 'Sign-in security', to: '/sign-in-security' },
          ],
        },
        {
          title: 'More',
          items: [
            { label: 'NuGet', href: nuget },
            { label: 'GitHub', href: repository },
          ],
        },
      ],
      copyright: `Copyright © ${new Date().getFullYear()} Marcel Roozekrans. Built with Docusaurus.`,
    },
    prism: {
      theme: prismThemes.github,
      darkTheme: prismThemes.dracula,
      additionalLanguages: ['csharp', 'bash', 'json', 'yaml'],
    },
  } satisfies Preset.ThemeConfig,
};

export default config;
