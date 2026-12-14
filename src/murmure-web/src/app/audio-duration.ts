export function formatAudioDuration(duration: number, showShortSeconds = false): string {
  const totalSeconds = Math.max(0, Math.floor(duration));

  if (showShortSeconds && totalSeconds < 60) {
    return `${totalSeconds} s`;
  }

  const minutes = Math.floor(totalSeconds / 60);
  const seconds = String(totalSeconds % 60).padStart(2, '0');

  return `${minutes}:${seconds}`;
}
