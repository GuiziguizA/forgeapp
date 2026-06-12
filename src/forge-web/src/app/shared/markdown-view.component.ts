import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { marked } from 'marked';

/**
 * Rend du Markdown en HTML formaté (titres, listes, gras, code).
 * Le HTML est injecté via [innerHTML] : Angular applique sa sanitization native
 * (suppression des scripts/handlers) — pas de bypassSecurityTrust.
 */
@Component({
  selector: 'app-markdown-view',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<div class="markdown-body font-body-md text-body-md text-on-surface" [innerHTML]="html()"></div>`,
})
export class MarkdownViewComponent {
  readonly content = input<string>('');

  readonly html = computed<string>(() => {
    const raw = this.content() ?? '';
    if (!raw.trim()) return '';
    // marked.parse est synchrone tant qu'aucune extension async n'est enregistrée.
    return marked.parse(raw, { async: false, gfm: true, breaks: true }) as string;
  });
}
