import { useState } from 'react';
import { api, date } from './api';
import { Empty, ErrorBox, Field, Form, Loading, Modal, Table, useData, val } from './components';
import type { PageProps } from './Management';
import type { Order } from './types';

interface Document {
  id: string;
  kind: 'Terms' | 'Privacy';
  revision: number;
  title: string;
  body: string;
  sha256: string;
  reviewReference: string;
  actor: string;
  createdAt: string;
  draft: boolean;
}
interface Dossier {
  id: string;
  revision: number;
  sha256: string;
  reason: string;
  createdAt: string;
  snapshot: object;
}
interface Acceptance {
  id: string;
  dossierId: string;
  personName: string;
  method: string;
  evidenceId: string | null;
  createdAt: string;
  notes: string;
}
interface Challenge {
  id: string;
  dossierId: string;
  expiresAt: string;
  usedAt: string | null;
  revokedAt: string | null;
  version: number;
}
interface LegalData {
  notice: string;
  dossiers: Dossier[];
  acceptances: Acceptance[];
  challenges: Challenge[];
}
const kinds = { Terms: 'Condiciones generales', Privacy: 'Privacidad' };
const methods: Record<string, string> = {
  SignedDocument: 'Documento firmado',
  EmailRecord: 'Constancia de correo',
  RecordedConsent: 'Consentimiento documentado',
  TokenPossession: 'Token de un uso · identidad declarada',
};
const notice =
  'BORRADOR · Pendiente de validación profesional. No acredita cumplimiento jurídico ni firma electrónica certificada.';

export function LegalDocuments({ revision, refresh, isAdmin }: PageProps) {
  const { data, error, loading } = useData<Document[]>('/legal/documents', revision);
  const [create, setCreate] = useState(false);
  const [selected, setSelected] = useState<Document>();
  return (
    <>
      <p className="alert warning">{notice}</p>
      <div className="section-toolbar">
        <p>Versiones originales de condiciones y privacidad. Cada cambio crea una versión nueva.</p>
        {isAdmin && (
          <button className="primary" onClick={() => setCreate(true)}>
            Nueva versión legal
          </button>
        )}
      </div>
      <ErrorBox message={error} />
      <section className="panel">
        {loading && !data ? (
          <Loading />
        ) : data?.length ? (
          <Table headers={['Título', 'Tipo', 'Versión', 'Fecha', '']}>
            {data.map((d) => (
              <tr key={d.id}>
                <td>{d.title}</td>
                <td>{kinds[d.kind]}</td>
                <td>{d.revision} · <span className="badge tone-warning">Borrador</span></td>
                <td>{date(d.createdAt)}</td>
                <td>
                  <button onClick={() => setSelected(d)}>Leer documento</button>
                </td>
              </tr>
            ))}
          </Table>
        ) : (
          <Empty>No hay documentos. Agrega el texto real que será sometido a revisión profesional.</Empty>
        )}
      </section>
      {create && (
        <Modal title="Nueva versión legal · borrador" onClose={() => setCreate(false)}>
          <Form
            label="Guardar versión legal"
            onDone={() => {
              setCreate(false);
              refresh();
            }}
            onSubmit={(f, key) =>
              api(
                '/legal/documents',
                {
                  kind: val(f, 'kind'),
                  title: val(f, 'title'),
                  body: val(f, 'body'),
                  reviewReference: val(f, 'review'),
                },
                'POST',
                key,
              )
            }
          >
            <Field label="Tipo de documento">
              <select name="kind">
                {Object.entries(kinds).map(([k, text]) => (
                  <option key={k} value={k}>
                    {text}
                  </option>
                ))}
              </select>
            </Field>
            <Field label="Título del documento">
              <input name="title" required maxLength={180} />
            </Field>
            <Field label="Texto del borrador">
              <textarea name="body" rows={12} required maxLength={12000} />
            </Field>
            <Field label="Referencia de revisión pendiente (opcional)">
              <input name="review" maxLength={1000} />
            </Field>
            <p className="fine">Guardar una referencia no aprueba el documento ni habilita uso comercial.</p>
          </Form>
        </Modal>
      )}
      {selected && (
        <Modal title={`${selected.title} · v${selected.revision}`} onClose={() => setSelected(undefined)}>
          <p className="alert">{notice}</p>
          <p style={{ whiteSpace: 'pre-wrap' }}>{selected.body}</p>
          <p className="fine">Referencia de revisión: {selected.reviewReference || 'Sin referencia'}</p>
          <p className="fine mono" style={{ overflowWrap: 'anywhere' }}>
            SHA-256: {selected.sha256}
          </p>
        </Modal>
      )}
    </>
  );
}

export function OrderLegal({
  order,
  revision,
  refresh,
  canOperate,
}: Pick<PageProps, 'revision' | 'refresh' | 'canOperate'> & { order: Order }) {
  const { data, error, loading } = useData<LegalData>(`/orders/${order.id}/legal`, revision);
  const documents = useData<Document[]>('/legal/documents', revision);
  const evidence = useData<{ evidence: { id: string; fileName: string }[] }>(
    `/orders/${order.id}/custody`,
    revision,
  );
  const [selected, setSelected] = useState<Dossier>();
  return (
    <section className="panel">
      <h2>Expediente legal y carta de porte</h2>
      <p className="alert">{notice}</p>
      <ErrorBox message={error || documents.error || evidence.error} />
      {canOperate && order.acceptedQuoteId && (
        <details>
          <summary>Emitir expediente y carta de porte</summary>
          <Form
            label="Emitir expediente de borrador"
            onDone={refresh}
            onSubmit={(f, key) =>
              api(
                `/orders/${order.id}/legal`,
                {
                  orderVersion: order.version,
                  termsId: val(f, 'terms'),
                  privacyId: val(f, 'privacy'),
                  reason: val(f, 'reason'),
                },
                'POST',
                key,
              )
            }
          >
            <div className="form-grid">
              {(['Terms', 'Privacy'] as const).map((kind) => (
                <Field key={kind} label={`Versión de ${kinds[kind].toLowerCase()}`}>
                  <select name={kind === 'Terms' ? 'terms' : 'privacy'} required defaultValue="">
                    <option value="">Selecciona una versión</option>
                    {documents.data
                      ?.filter((d) => d.kind === kind)
                      .map((d) => (
                        <option key={d.id} value={d.id}>
                          {d.title} · v{d.revision}
                        </option>
                      ))}
                  </select>
                </Field>
              ))}
            </div>
            <Field label="Motivo de emisión del expediente">
              <input name="reason" required maxLength={1000} />
            </Field>
            <p className="fine">
              Conserva las condiciones aceptadas y las constancias de custodia existentes al emitir. Los
              cambios posteriores requieren una nueva versión.
            </p>
          </Form>
        </details>
      )}
      {loading && !data ? (
        <Loading />
      ) : data?.dossiers.length ? (
        <Table headers={['Versión', 'Emisión', 'Motivo', 'Aceptación', '']}>
          {data.dossiers.map((d) => {
            const accepted = data.acceptances.find((a) => a.dossierId === d.id);
            return (
              <tr key={d.id}>
                <td>{d.revision} · Borrador</td>
                <td>{date(d.createdAt)}</td>
                <td>{d.reason}</td>
                <td>
                  {accepted ? `${accepted.personName} · ${methods[accepted.method]}` : 'Sin constancia'}
                </td>
                <td>
                  <a href={`/api/orders/${order.id}/legal/${d.id}/waybill`}>Descargar carta de porte</a>
                  <button onClick={() => setSelected(d)}>Ver expediente legal</button>
                </td>
              </tr>
            );
          })}
        </Table>
      ) : (
        <Empty>
          Sin versiones emitidas. Requiere pedido confirmado y documentos de condiciones y privacidad.
        </Empty>
      )}
      {selected && (
        <Modal title={`Expediente legal · v${selected.revision}`} onClose={() => setSelected(undefined)}>
          <p className="alert">{notice}</p>
          <p className="fine mono" style={{ overflowWrap: 'anywhere' }}>
            SHA-256: {selected.sha256}
          </p>
          <details>
            <summary>Datos originales del expediente</summary>
            <pre>{JSON.stringify(selected.snapshot, null, 2)}</pre>
          </details>
          {data?.acceptances
            .filter((a) => a.dossierId === selected.id)
            .map((a) => (
              <section key={a.id}>
                <h3>Constancia de aceptación</h3>
                <p>
                  {a.personName} · {methods[a.method]} · {date(a.createdAt)}
                </p>
                <p>{a.notes}</p>
                {a.evidenceId && (
                  <a href={`/api/orders/${order.id}/evidence/${a.evidenceId}/download`}>
                    Descargar evidencia de aceptación
                  </a>
                )}
              </section>
            ))}
          {canOperate && !data?.acceptances.some((a) => a.dossierId === selected.id) && (
            <Form
              label="Registrar constancia documentada"
              onDone={refresh}
              onSubmit={(f, key) =>
                api(
                  `/orders/${order.id}/legal/${selected.id}/acceptance`,
                  {
                    personName: val(f, 'person'),
                    method: val(f, 'method'),
                    evidenceId: val(f, 'evidence'),
                    notes: val(f, 'notes'),
                  },
                  'POST',
                  key,
                )
              }
            >
              <h3>Registrar aceptación documentada</h3>
              <p className="fine">
                Carga antes la evidencia privada en Custodia. El operador declara su recepción; este registro
                no verifica por sí solo la identidad o la validez jurídica.
              </p>
              <Field label="Persona que acepta el documento">
                <input name="person" required maxLength={160} />
              </Field>
              <Field label="Medio de aceptación">
                <select name="method">
                  {Object.entries(methods)
                    .filter(([k]) => k !== 'TokenPossession')
                    .map(([k, text]) => (
                      <option key={k} value={k}>
                        {text}
                      </option>
                    ))}
                </select>
              </Field>
              <Field label="Evidencia de aceptación">
                <select name="evidence" required defaultValue="">
                  <option value="">Selecciona la constancia</option>
                  {evidence.data?.evidence.map((e) => (
                    <option key={e.id} value={e.id}>
                      {e.fileName}
                    </option>
                  ))}
                </select>
              </Field>
              <Field label="Referencia y alcance de la constancia">
                <textarea name="notes" required maxLength={1000} />
              </Field>
            </Form>
          )}
          {data?.challenges
            .filter((c) => c.dossierId === selected.id && !c.usedAt && !c.revokedAt)
            .map((c) => (
              <section key={c.id}>
                <p>Acceso temporal de integración · vence {date(c.expiresAt)}</p>
                {canOperate && (
                  <Form
                    label="Revocar acceso temporal"
                    onDone={refresh}
                    onSubmit={(f, key) =>
                      api(
                        `/legal/challenges/${c.id}/revoke`,
                        { version: c.version, reason: val(f, 'reason') },
                        'POST',
                        key,
                      )
                    }
                  >
                    <Field label="Motivo de revocación">
                      <input name="reason" required maxLength={1000} />
                    </Field>
                  </Form>
                )}
              </section>
            ))}
        </Modal>
      )}
    </section>
  );
}
