import { ComponentFixture, TestBed } from '@angular/core/testing';

import { project } from '../testing';
import { ChatPanel } from './chat-panel';

describe('ChatPanel', () => {
  let fixture: ComponentFixture<ChatPanel>;
  let element: HTMLElement;
  let sent: string[];

  beforeEach(async () => {
    fixture = TestBed.createComponent(ChatPanel);
    element = fixture.nativeElement;
    fixture.componentRef.setInput('messages', project().messages);
    sent = [];
    fixture.componentInstance.send.subscribe((content) => sent.push(content));
    await fixture.whenStable();
  });

  const textarea = () => element.querySelector<HTMLTextAreaElement>('textarea')!;

  const type = (value: string) => {
    textarea().value = value;
    textarea().dispatchEvent(new Event('input'));
  };

  const submit = async () => {
    element.querySelector('form')!.dispatchEvent(new Event('submit'));
    await fixture.whenStable();
  };

  it('mostra i messaggi in un log accessibile, distinguendo utente e portale', () => {
    const log = element.querySelector('[role="log"]')!;
    const items = log.querySelectorAll('li');

    expect(log.getAttribute('aria-live')).toBe('polite');
    expect(items.length).toBe(2);
    expect(items[0].className).toContain('message-user');
    expect(items[0].textContent).toContain('Tu:');
    expect(items[1].className).toContain('message-assistant');
    expect(items[1].textContent).toContain('Quanto dovrebbe essere alto?');
  });

  it('invia il testo ripulito e lo lascia nel campo finché il genitore non lo svuota', async () => {
    type('  Alto 30 cm  ');
    await submit();

    expect(sent).toEqual(['Alto 30 cm']);
    expect(textarea().value).toBe('  Alto 30 cm  ');

    fixture.componentInstance.clear();
    await fixture.whenStable();
    expect(textarea().value).toBe('');
  });

  it('non invia messaggi vuoti', async () => {
    type('   ');
    await submit();

    expect(sent).toEqual([]);
  });

  it('Ctrl + Invio invia, Invio da solo no', async () => {
    type('Ciao');
    textarea().dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));
    textarea().dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', ctrlKey: true }));

    expect(sent).toEqual(['Ciao']);
  });

  it('mentre il portale risponde mostra l\'attesa e non invia', async () => {
    fixture.componentRef.setInput('busy', true);
    await fixture.whenStable();
    type('Ciao');
    await submit();

    expect(element.querySelector('.message-typing')?.textContent).toContain('Sto pensando');
    expect(element.querySelectorAll('.message-typing .typing-dots span')).toHaveLength(3);
    expect(element.querySelector<HTMLButtonElement>('button[type="submit"]')!.disabled).toBe(true);
    expect(textarea()).not.toBeNull();
    expect(sent).toEqual([]);
  });

  it('a progetto completato la conversazione è solo consultabile', async () => {
    fixture.componentRef.setInput('canSend', false);
    await fixture.whenStable();

    expect(element.querySelector('form')).toBeNull();
    expect(element.querySelectorAll('[role="log"] li').length).toBe(2);
  });
});
