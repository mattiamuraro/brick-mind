import { TestBed } from '@angular/core/testing';

import { AvailabilityBadge } from './availability-badge';

describe('AvailabilityBadge', () => {
  it.each([
    [true, 'Disponibile', 'badge-available'],
    [false, 'Fuori produzione', 'badge-retired'],
    [null, 'Disponibilità non nota', 'badge-unknown'],
  ])('available=%s → "%s"', async (available, label, cssClass) => {
    const fixture = TestBed.createComponent(AvailabilityBadge);
    fixture.componentRef.setInput('available', available);
    await fixture.whenStable();

    const badge: HTMLElement = fixture.nativeElement.querySelector('.badge');
    expect(badge.textContent).toBe(label);
    expect(badge.classList).toContain(cssClass);
  });
});
