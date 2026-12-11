import { ComponentRef } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';

import { Pagination } from './pagination';

describe('Pagination', () => {
  let fixture: ComponentFixture<Pagination>;
  let ref: ComponentRef<Pagination>;

  beforeEach(() => {
    fixture = TestBed.createComponent(Pagination);
    ref = fixture.componentRef;
  });

  const buttons = () => Array.from<HTMLButtonElement>(fixture.nativeElement.querySelectorAll('button'));

  it('non si mostra con una sola pagina', async () => {
    ref.setInput('page', 1);
    ref.setInput('totalPages', 1);
    await fixture.whenStable();

    expect(fixture.nativeElement.querySelector('nav')).toBeNull();
  });

  it('chiede la pagina precedente o successiva e disabilita gli estremi', async () => {
    ref.setInput('page', 1);
    ref.setInput('totalPages', 3);
    const pages: number[] = [];
    fixture.componentInstance.pageChange.subscribe((page) => pages.push(page));
    await fixture.whenStable();

    const [previous, next] = buttons();
    expect(fixture.nativeElement.textContent).toContain('Pagina 1 di 3');
    expect(previous.disabled).toBe(true);

    next.click();
    ref.setInput('page', 3);
    await fixture.whenStable();

    expect(pages).toEqual([2]);
    expect(buttons()[1].disabled).toBe(true);
  });
});
