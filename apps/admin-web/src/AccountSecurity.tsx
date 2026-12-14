import { useState } from 'react';
import { api } from './api';
import { Field, Form, Modal } from './components';
import type { User } from './types';

export function AccountSecurityDialog({
  user,
  onClose,
  onChanged,
}: {
  user: User;
  onClose: () => void;
  onChanged: () => void;
}) {
  const [setup, setSetup] = useState<{ sharedKey: string; authenticatorUri: string } | null>(null);
  return (
    <Modal title="Seguridad de la cuenta" onClose={onClose}>
      <section className="panel">
        <h3>Autenticación en dos pasos</h3>
        {user.twoFactorEnabled ? (
          <>
            <p>Activada con una aplicación compatible con códigos TOTP.</p>
            <Form
              label="Desactivar y cerrar sesión"
              onDone={onChanged}
              onSubmit={(f, key) =>
                api(
                  '/auth/2fa/disable',
                  { currentPassword: String(f.get('currentPassword')), code: String(f.get('code')) },
                  'POST',
                  key,
                )
              }
            >
              <Field label="Contraseña actual">
                <input
                  type="password"
                  name="currentPassword"
                  maxLength={1024}
                  required
                  autoComplete="current-password"
                />
              </Field>
              <Field label="Código actual del autenticador">
                <input
                  name="code"
                  inputMode="numeric"
                  pattern="[0-9]{6}"
                  maxLength={6}
                  required
                  autoComplete="one-time-code"
                />
              </Field>
            </Form>
          </>
        ) : setup ? (
          <>
            <p>
              Agrega la cuenta manualmente en una aplicación compatible. Guarda la clave en un lugar seguro;
              se muestra solo en este paso.
            </p>
            <Field label="Clave manual del autenticador">
              <input readOnly value={setup.sharedKey} autoComplete="off" />
            </Field>
            <Field label="URI del autenticador">
              <textarea readOnly value={setup.authenticatorUri} rows={3} />
            </Field>
            <Form
              label="Activar autenticador y cerrar sesión"
              onDone={onChanged}
              onSubmit={(f, key) => api('/auth/2fa/enable', { code: String(f.get('code')) }, 'POST', key)}
            >
              <Field label="Código de verificación de seis dígitos">
                <input
                  name="code"
                  inputMode="numeric"
                  pattern="[0-9]{6}"
                  maxLength={6}
                  required
                  autoComplete="one-time-code"
                />
              </Field>
            </Form>
          </>
        ) : (
          <>
            <p>Usa una aplicación compatible con códigos TOTP. Esta configuración no tiene costo externo.</p>
            <Form
              label="Generar clave de autenticador"
              onSubmit={async (_f, key) => {
                const response = await api<{ sharedKey: string; authenticatorUri: string }>(
                  '/auth/2fa/setup',
                  {},
                  'POST',
                  key,
                );
                if (!response.sharedKey || !response.authenticatorUri)
                  throw new Error(
                    'La clave se generó. Si el resultado se perdió, inicia otra configuración.',
                  );
                setSetup(response);
              }}
            >
              <p className="fine">Confirma el primer código antes de que quede activa.</p>
            </Form>
          </>
        )}
      </section>
      <section className="panel">
        <h3>Contraseña</h3>
        <p className="muted">Al actualizarla se cerrará esta sesión. Se requiere la contraseña actual.</p>
        <Form
          label="Actualizar contraseña y salir"
          onDone={onChanged}
          onSubmit={(f, key) =>
            api(
              '/auth/password',
              {
                currentPassword: String(f.get('currentPassword')),
                newPassword: String(f.get('newPassword')),
              },
              'POST',
              key,
            )
          }
        >
          <Field label="Contraseña actual">
            <input
              type="password"
              name="currentPassword"
              maxLength={1024}
              required
              autoComplete="current-password"
            />
          </Field>
          <Field
            label="Contraseña nueva"
            hint="Mínimo 12 caracteres, mayúscula, minúscula, número y símbolo."
          >
            <input
              type="password"
              name="newPassword"
              minLength={12}
              maxLength={1024}
              required
              autoComplete="new-password"
            />
          </Field>
        </Form>
      </section>
    </Modal>
  );
}
