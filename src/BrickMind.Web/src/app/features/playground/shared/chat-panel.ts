import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  afterRenderEffect,
  computed,
  inject,
  input,
  output,
  viewChild,
} from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';

import { PlaygroundMessage } from '../playground.models';

export const MESSAGE_MAX_LENGTH = 2000;

/**
 * Conversazione con il portale. Il testo resta nel campo finché il messaggio non è stato accettato:
 * il genitore chiama {@link ChatPanel.clear} dopo l'invio riuscito.
 */
@Component({
  selector: 'bm-chat-panel',
  imports: [ReactiveFormsModule],
  templateUrl: './chat-panel.html',
  styleUrl: './chat-panel.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ChatPanel {
  readonly messages = input.required<PlaygroundMessage[]>();
  /** Il portale sta elaborando una risposta. */
  readonly busy = input(false);
  /** Falso a progetto completato: la conversazione resta solo consultabile. */
  readonly canSend = input(true);
  readonly placeholder = input('Scrivi al portale…');
  /**
   * Il portale sta rispondendo in background: testo mostrato al posto della risposta. Nel frattempo
   * si può già scrivere il messaggio successivo; il pulsante di invio diventa "Interrompi".
   */
  readonly pending = input<string | null>(null);

  readonly send = output<string>();
  readonly stop = output<void>();

  protected readonly maxLength = MESSAGE_MAX_LENGTH;

  private readonly log = viewChild<ElementRef<HTMLElement>>('log');

  protected readonly form = inject(NonNullableFormBuilder).group({
    content: ['', [Validators.required, Validators.maxLength(MESSAGE_MAX_LENGTH)]],
  });

  protected readonly messageCount = computed(() => this.messages().length);

  constructor() {
    // Mostra sempre l'ultimo messaggio.
    afterRenderEffect(() => {
      this.messageCount();
      this.busy();
      this.pending();
      const log = this.log()?.nativeElement;
      if (log) log.scrollTop = log.scrollHeight;
    });
  }

  clear(): void {
    this.form.reset();
  }

  protected submit(): void {
    const content = this.form.getRawValue().content.trim();
    if (!content || this.busy() || this.pending() || !this.canSend()) return;
    this.send.emit(content);
  }

  /** Invio con Ctrl/Cmd + Invio, come nelle chat più comuni; Invio da solo va a capo. */
  protected onKeydown(event: KeyboardEvent): void {
    if (event.key === 'Enter' && (event.ctrlKey || event.metaKey)) {
      event.preventDefault();
      this.submit();
    }
  }
}
