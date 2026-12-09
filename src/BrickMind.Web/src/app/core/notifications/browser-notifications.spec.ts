import { DOCUMENT } from '@angular/common';
import { TestBed } from '@angular/core/testing';

import { BrowserNotifications } from './browser-notifications';

describe('BrowserNotifications', () => {
  const setup = (api: unknown, visibilityState: DocumentVisibilityState = 'visible') => {
    TestBed.configureTestingModule({
      providers: [{ provide: DOCUMENT, useValue: { defaultView: { Notification: api, focus: vi.fn() }, visibilityState } }],
    });
    return TestBed.inject(BrowserNotifications);
  };

  it('senza supporto nel browser non propone nulla', () => {
    const notifications = setup(undefined);

    expect(notifications.permission()).toBe('unsupported');
    expect(notifications.canAsk()).toBe(false);
  });

  it('chiede il permesso e poi mostra le notifiche', async () => {
    const created: { title: string; options: NotificationOptions }[] = [];
    const api = Object.assign(
      function (this: object, title: string, options: NotificationOptions) {
        created.push({ title, options });
      },
      { permission: 'default', requestPermission: vi.fn().mockResolvedValue('granted') },
    );
    const notifications = setup(api, 'hidden');

    expect(notifications.canAsk()).toBe(true);
    expect(await notifications.requestPermission()).toBe(true);
    notifications.show('BrickMind', 'Pronto');

    expect(notifications.isPageHidden()).toBe(true);
    expect(created).toEqual([{ title: 'BrickMind', options: expect.objectContaining({ body: 'Pronto' }) }]);
  });

  it('senza permesso non mostra nulla', () => {
    const api = Object.assign(vi.fn(), { permission: 'denied' });
    const notifications = setup(api);

    notifications.show('BrickMind', 'Pronto');

    expect(api).not.toHaveBeenCalled();
    expect(notifications.canAsk()).toBe(false);
  });
});
