import {
  AfterViewInit,
  Directive,
  ElementRef,
  HostListener,
  Input,
  OnChanges,
  OnDestroy,
  inject,
} from '@angular/core';

@Directive({ selector: 'textarea[appAutoResize]' })
export class AutoResizeDirective implements AfterViewInit, OnChanges, OnDestroy {
  @Input() appAutoResize = '';

  private readonly textarea = inject(ElementRef<HTMLTextAreaElement>).nativeElement;
  private resizeObserver?: ResizeObserver;
  private animationFrame = 0;
  private previousWidth = 0;

  ngAfterViewInit(): void {
    this.resizeObserver = new ResizeObserver(([entry]) => {
      if (entry.contentRect.width !== this.previousWidth) {
        this.previousWidth = entry.contentRect.width;
        this.scheduleResize();
      }
    });

    this.resizeObserver.observe(this.textarea);
    this.scheduleResize();
  }

  ngOnChanges(): void {
    this.scheduleResize();
  }

  @HostListener('input')
  scheduleResize(): void {
    cancelAnimationFrame(this.animationFrame);
    this.animationFrame = requestAnimationFrame(() => this.resizeToContent());
  }

  private resizeToContent(): void {
    const maximumHeight = Number.parseFloat(getComputedStyle(this.textarea).maxHeight);

    // Reset first so deleting text or sending a message also shrinks the field.
    this.textarea.style.height = 'auto';
    this.textarea.style.overflowY = 'hidden';

    const contentHeight = this.textarea.scrollHeight;
    this.textarea.style.height = `${Math.min(contentHeight, maximumHeight)}px`;
    this.textarea.style.overflowY = contentHeight > maximumHeight ? 'auto' : 'hidden';
  }

  ngOnDestroy(): void {
    cancelAnimationFrame(this.animationFrame);
    this.resizeObserver?.disconnect();
  }
}
