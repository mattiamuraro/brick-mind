const DEFAULT_URL = '/home';

/**
 * Accetta solo URL relativi interni all'app, per evitare open redirect
 * (es. `//evil.com` o `https://evil.com`).
 */
export function safeReturnUrl(url: string | null | undefined): string {
  if (!url || !url.startsWith('/') || url.startsWith('//') || url.startsWith('/\\')) {
    return DEFAULT_URL;
  }

  return url.startsWith('/login') || url.startsWith('/register') ? DEFAULT_URL : url;
}
