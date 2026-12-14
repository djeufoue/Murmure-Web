import { Directive, ElementRef, inject, OnDestroy, signal } from '@angular/core';

@Directive({
  selector: '[chatViewport]',
  exportAs: 'viewport',
  host: { '[class.handheld]': 'handheld()' },
})
export class ChatViewport implements OnDestroy {
  private readonly host = inject(ElementRef<HTMLElement>).nativeElement;
  private readonly touch = matchMedia('(pointer: coarse), (hover: none) and (any-pointer: coarse)');
  readonly handheld = signal(this.isTouch());
  private pane?: HTMLElement;
  private pinned = true;
  private readonly observer = new ResizeObserver(() => {
    if (this.pinned && this.pane) {
      this.pane.scrollTo({ top: this.pane.scrollHeight, behavior: 'instant' });
    }
  });
  private isTouch() {
    return (
      this.touch.matches ||
      (navigator.maxTouchPoints > 1 &&
        matchMedia('(any-pointer: coarse)').matches &&
        !matchMedia('(hover:hover) and (pointer:fine)').matches &&
        Math.min(screen.width, screen.height) <= 1024)
    );
  }
  private readonly remember = () => {
    const p = this.pane;
    this.pinned = !p || p.scrollHeight - p.scrollTop - p.clientHeight < 60;
  };
  private readonly update = () => {
    const v = window.visualViewport;
    this.handheld.set(this.isTouch());
    const active = v && v.scale === 1;
    this.host.style.setProperty('--available', active ? v.height + 'px' : '100dvh');
    this.host.style.setProperty('--offset', active ? v.offsetTop + 'px' : '0px');
    this.host.classList.toggle('keyboard', !!active && window.innerHeight - v.height > 100);
  };
  constructor() {
    this.update();
    window.visualViewport?.addEventListener('resize', this.update);
    window.visualViewport?.addEventListener('scroll', this.update);
    this.touch.addEventListener('change', this.update);
    window.addEventListener('resize', this.update);
  }
  observe(pane?: HTMLElement) {
    this.pane?.removeEventListener('scroll', this.remember);
    this.observer.disconnect();
    this.pane = pane;
    this.pinned = true;
    if (pane) {
      pane.addEventListener('scroll', this.remember);
      this.observer.observe(pane);
    }
  }
  ngOnDestroy() {
    this.observe();
    window.visualViewport?.removeEventListener('resize', this.update);
    window.visualViewport?.removeEventListener('scroll', this.update);
    this.touch.removeEventListener('change', this.update);
    window.removeEventListener('resize', this.update);
  }
}
