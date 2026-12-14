import { Directive, EventEmitter, HostListener, OnDestroy, Output } from '@angular/core';

@Directive({ selector: '[appMessageGestures]' })
export class MessageGesturesDirective implements OnDestroy {
  @Output() replyGesture = new EventEmitter<void>();
  @Output() menuGesture = new EventEmitter<void>();

  private startX = 0;
  private startY = 0;
  private pointerId: number | null = null;
  private longPressTimer?: ReturnType<typeof setTimeout>;
  private longPressTriggered = false;

  @HostListener('pointerdown', ['$event'])
  startGesture(event: PointerEvent): void {
    if (
      event.pointerType === 'mouse' ||
      !event.isPrimary ||
      (event.target as HTMLElement).closest('button')
    ) {
      return;
    }
    this.cancelGesture();
    this.pointerId = event.pointerId;
    this.startX = event.clientX;
    this.startY = event.clientY;
    this.longPressTriggered = false;
    this.longPressTimer = setTimeout(() => {
      this.longPressTriggered = true;
      this.menuGesture.emit();
    }, 550);
  }

  @HostListener('pointermove', ['$event'])
  moveGesture(event: PointerEvent): void {
    if (event.pointerId !== this.pointerId) {
      return;
    }
    if (Math.abs(event.clientX - this.startX) > 10 || Math.abs(event.clientY - this.startY) > 10) {
      clearTimeout(this.longPressTimer);
    }
    if (Math.abs(event.clientY - this.startY) > 30) {
      this.cancelGesture();
    }
  }

  @HostListener('pointerup', ['$event'])
  finishGesture(event: PointerEvent): void {
    if (event.pointerId !== this.pointerId) {
      return;
    }
    if (
      !this.longPressTriggered &&
      event.clientX - this.startX > 65 &&
      Math.abs(event.clientY - this.startY) < 30
    ) {
      this.replyGesture.emit();
    }
    this.cancelGesture();
  }

  @HostListener('contextmenu', ['$event'])
  openContextMenu(event: Event): void {
    event.preventDefault();
    clearTimeout(this.longPressTimer);
    this.menuGesture.emit();
  }

  @HostListener('pointercancel')
  @HostListener('pointerleave')
  cancelGesture(): void {
    clearTimeout(this.longPressTimer);
    this.pointerId = null;
  }

  ngOnDestroy(): void {
    this.cancelGesture();
  }
}
