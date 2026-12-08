import { describe, expect, it } from 'vitest';
import { localInput, money, utc } from './api';
describe('horario operativo y dinero', () => {
  it('convierte El Salvador a UTC sin depender del navegador', () =>
    expect(utc('2026-12-08T21:00')).toBe('2026-12-09T03:00:00.000Z'));
  it('muestra la fecha de El Salvador al cruzar medianoche UTC', () =>
    expect(localInput('2026-12-09T03:00:00Z')).toBe('2026-12-08T21:00'));
  it('no inventa importes para valores no cotizados', () => expect(money(null)).toBe('—'));
  it('muestra centavos USD', () => expect(money(3.5)).toContain('3.50'));
});
