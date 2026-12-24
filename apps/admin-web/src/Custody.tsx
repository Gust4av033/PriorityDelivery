import { useState } from 'react';
import { api, date, localInput, utc } from './api';
import { Empty, ErrorBox, Field, Form, Table, useData, val } from './components';
import type { Order } from './types';

interface Evidence {
  id: string;
  fileName: string;
  contentType: string;
  size: number;
  sha256: string;
  description: string;
  actor: string;
  createdAt: string;
}
interface Receipt {
  id: string;
  stage: string;
  personName: string;
  exteriorCondition: string;
  notes: string;
  evidenceId: string | null;
  actor: string;
  createdAt: string;
}
interface Challenge {
  id: string;
  stage: string;
  expiresAt: string;
  attempts: number;
}
interface CustodyData {
  evidence: Evidence[];
  receipts: Receipt[];
  challenges: Challenge[];
}
const stages: Record<string, string> = { Pickup: 'Recolección', Delivery: 'Entrega', Return: 'Devolución' };
const newCode = () => String(crypto.getRandomValues(new Uint32Array(1))[0] % 100000000).padStart(8, '0');
export function Custody({
  order,
  revision,
  refresh,
  canOperate,
}: {
  order: Order;
  revision: number;
  refresh: () => void;
  canOperate: boolean;
}) {
  const { data, error } = useData<CustodyData>(`/orders/${order.id}/custody`, revision);
  const [code, setCode] = useState(newCode);
  const active = !!order.acceptedQuoteId && !['Delivered', 'Returned', 'Cancelled'].includes(order.status);
  return (
    <section className="panel">
      <h2>Cadena de custodia y evidencias</h2>
      <ErrorBox message={error} />
      <p className="fine">
        Originales privados y auditables. Archivos PNG, JPEG o PDF, hasta 2 MiB. Los códigos acreditan la
        comprobación operativa registrada; no sustituyen la validación jurídica de una firma.
      </p>
      {data?.evidence.length ? (
        <Table headers={['Archivo', 'Descripción', 'Registrado', 'Integridad']}>
          {data.evidence.map((e) => (
            <tr key={e.id}>
              <td>
                <a href={`/api/orders/${order.id}/evidence/${e.id}/download`}>{e.fileName} ↓</a>
                <small>{Math.ceil(e.size / 1024)} KiB</small>
              </td>
              <td>{e.description}</td>
              <td>
                {date(e.createdAt)}
                <small>{e.actor}</small>
              </td>
              <td>
                <details>
                  <summary>SHA-256</summary>
                  <code>{e.sha256}</code>
                </details>
              </td>
            </tr>
          ))}
        </Table>
      ) : (
        <Empty>Sin evidencias adjuntas.</Empty>
      )}
      {canOperate && (
        <details>
          <summary>Adjuntar evidencia privada</summary>
          <Form
            label="Guardar evidencia"
            onDone={refresh}
            onSubmit={async (f, key) => {
              const file = f.get('file') as File;
              if (!file?.size || file.size > 2097152)
                throw new Error('Selecciona un archivo de hasta 2 MiB.');
              const content = await new Promise<string>((resolve, reject) => {
                const reader = new FileReader();
                reader.onload = () => resolve(String(reader.result).split(',')[1]);
                reader.onerror = () => reject(new Error('No se pudo leer el archivo.'));
                reader.readAsDataURL(file);
              });
              return api(
                `/orders/${order.id}/evidence`,
                { fileName: file.name, contentType: file.type, content, description: val(f, 'description') },
                'POST',
                key,
              );
            }}
          >
            <Field label="Archivo de evidencia">
              <input type="file" name="file" accept="image/png,image/jpeg,application/pdf" required />
            </Field>
            <Field label="Descripción de la evidencia">
              <input name="description" maxLength={1000} required />
            </Field>
          </Form>
        </details>
      )}
      <h3>Constancias de recepción y entrega</h3>
      {data?.receipts.length ? (
        <Table headers={['Etapa', 'Persona', 'Estado exterior', 'Fecha y operador']}>
          {data.receipts.map((r) => (
            <tr key={r.id}>
              <td>{stages[r.stage]}</td>
              <td>
                {r.personName}
                <small>{r.notes}</small>
              </td>
              <td>{r.exteriorCondition}</td>
              <td>
                {date(r.createdAt)}
                <small>{r.actor}</small>
              </td>
            </tr>
          ))}
        </Table>
      ) : (
        <Empty>Aún no se han registrado constancias.</Empty>
      )}
      {canOperate && active && (
        <div className="form-grid">
          <details>
            <summary>Emitir código de una etapa</summary>
            <Form
              label="Activar código"
              onDone={refresh}
              onSubmit={(f, key) =>
                api(
                  `/orders/${order.id}/custody/challenges`,
                  { stage: val(f, 'stage'), code: val(f, 'code'), expiresAt: utc(val(f, 'expiresAt')) },
                  'POST',
                  key,
                )
              }
            >
              <Field label="Etapa del código">
                <select name="stage">
                  {Object.entries(stages)
                    .filter(([s]) => !data?.receipts.some((r) => r.stage === s))
                    .map(([s, label]) => (
                      <option key={s} value={s}>
                        {label}
                      </option>
                    ))}
                </select>
              </Field>
              <Field label="Código que se verificará">
                <input name="code" value={code} readOnly />
              </Field>
              <button type="button" onClick={() => setCode(newCode())}>
                Generar otro código
              </button>
              <Field label="Vencimiento · El Salvador">
                <input
                  name="expiresAt"
                  type="datetime-local"
                  defaultValue={localInput(new Date(Date.now() + 2 * 3600000).toISOString())}
                  required
                />
              </Field>
              <p className="fine">
                Comunícalo únicamente a la persona que entregará o recibirá. Al emitir uno nuevo se revoca el
                anterior de esa etapa. El código no se vuelve a mostrar desde el servidor.
              </p>
            </Form>
          </details>
          <details>
            <summary>Verificar código y guardar constancia</summary>
            <Form
              label="Verificar y registrar constancia"
              onDone={refresh}
              onSubmit={(f, key) =>
                api(
                  `/orders/${order.id}/custody/receipts`,
                  {
                    version: order.version,
                    challengeId: val(f, 'challengeId'),
                    code: val(f, 'code'),
                    personName: val(f, 'personName'),
                    exteriorCondition: val(f, 'exteriorCondition'),
                    notes: val(f, 'notes'),
                    evidenceId: val(f, 'evidenceId') || null,
                  },
                  'POST',
                  key,
                )
              }
            >
              <Field label="Código activo para verificar">
                <select name="challengeId" required>
                  <option value="">Seleccionar etapa…</option>
                  {data?.challenges.map((c) => (
                    <option key={c.id} value={c.id}>
                      {stages[c.stage]} · {date(c.expiresAt)} · {c.attempts}/5 intentos
                    </option>
                  ))}
                </select>
              </Field>
              <Field label="Código recibido de la persona">
                <input
                  name="code"
                  inputMode="numeric"
                  pattern="[0-9]{8}"
                  maxLength={8}
                  required
                  autoComplete="off"
                />
              </Field>
              <Field label="Nombre de quien entrega o recibe">
                <input name="personName" maxLength={160} required />
              </Field>
              <Field label="Estado exterior comprobado">
                <input name="exteriorCondition" maxLength={1000} required />
              </Field>
              <Field label="Evidencia vinculada (opcional)">
                <select name="evidenceId">
                  <option value="">Sin archivo vinculado</option>
                  {data?.evidence.map((e) => (
                    <option value={e.id} key={e.id}>
                      {e.fileName}
                    </option>
                  ))}
                </select>
              </Field>
              <Field label="Observaciones de custodia">
                <textarea name="notes" maxLength={1000} />
              </Field>
            </Form>
          </details>
        </div>
      )}
    </section>
  );
}
