import { useEffect, useId, useRef, useState, type FormEvent, type ReactNode } from 'react';
import { api } from './api';
import { statuses, type Status } from './types';

export function useData<T>(path: string, revision = 0) {
  const [data, setData] = useState<T>();
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(true);
  useEffect(() => {
    let alive = true;
    setLoading(true);
    setError('');
    api<T>(path)
      .then((x) => {
        if (alive) setData(x);
      })
      .catch((e) => {
        if (alive) setError(e.message);
      })
      .finally(() => {
        if (alive) setLoading(false);
      });
    return () => {
      alive = false;
    };
  }, [path, revision]);
  return { data, error, loading };
}
export function ErrorBox({ message }: { message: string }) {
  return message ? (
    <div className="alert error" role="alert">
      {message}
    </div>
  ) : null;
}
export function Empty({ children = 'Aún no hay registros.' }: { children?: ReactNode }) {
  return (
    <div className="empty">
      <span aria-hidden="true">○</span>
      <p>{children}</p>
    </div>
  );
}
export function Loading() {
  return (
    <p className="muted" role="status">
      Cargando datos…
    </p>
  );
}
export function Field({ label, children, hint }: { label: string; children: ReactNode; hint?: string }) {
  const id = useId();
  return (
    <label className="field">
      <span>{label}</span>
      {children}
      {hint && <small id={id}>{hint}</small>}
    </label>
  );
}
export function Form({
  onSubmit,
  children,
  label = 'Guardar',
  onDone,
}: {
  onSubmit: (data: FormData, key: string) => Promise<unknown>;
  children: ReactNode;
  label?: string;
  onDone?: () => void;
}) {
  const [pending, setPending] = useState(false);
  const [error, setError] = useState('');
  const [saved, setSaved] = useState(false);
  const key = useRef(crypto.randomUUID());
  const inFlight = useRef(false);
  async function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    if (inFlight.current) return;
    inFlight.current = true;
    setPending(true);
    setError('');
    setSaved(false);
    const data = new FormData(e.currentTarget);
    try {
      await onSubmit(data, key.current);
      key.current = crypto.randomUUID();
      setSaved(true);
      onDone?.();
    } catch (e) {
      setError(e instanceof Error ? e.message : 'No se pudo guardar.');
    } finally {
      inFlight.current = false;
      setPending(false);
    }
  }
  return (
    <form
      onSubmit={submit}
      onChange={() => {
        key.current = crypto.randomUUID();
        setSaved(false);
      }}
    >
      <fieldset disabled={pending}>
        {children}
        <ErrorBox message={error} />
        <div className="form-footer">
          <button className="primary" type="submit">
            {pending ? 'Guardando…' : label}
          </button>
          {saved && <span role="status">Guardado</span>}
        </div>
      </fieldset>
    </form>
  );
}
export function Modal({
  title,
  onClose,
  children,
}: {
  title: string;
  onClose: () => void;
  children: ReactNode;
}) {
  const ref = useRef<HTMLDialogElement>(null);
  const titleId = useId();
  useEffect(() => {
    ref.current?.showModal();
    const el = ref.current;
    return () => el?.close();
  }, []);
  return (
    <dialog ref={ref} className="modal" aria-labelledby={titleId} onCancel={onClose}>
      <div className="modal-head">
        <h2 id={titleId}>{title}</h2>
        <button onClick={onClose} aria-label="Cerrar" className="icon-button">
          ×
        </button>
      </div>
      {children}
    </dialog>
  );
}
export function Badge({ status }: { status: Status }) {
  return <span className={`badge status-${status}`}>{statuses[status]}</span>;
}
export function Table({ headers, children }: { headers: string[]; children: ReactNode }) {
  return (
    <div className="table-scroll">
      <table>
        <thead>
          <tr>
            {headers.map((x) => (
              <th key={x} scope="col">
                {x}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>{children}</tbody>
      </table>
    </div>
  );
}
export const val = (f: FormData, key: string) => String(f.get(key) ?? '').trim();
export const num = (f: FormData, key: string) => Number(val(f, key));
export const check = (f: FormData, key: string) => f.get(key) === 'on';
export function Check({
  name,
  label,
  checked = false,
  required = false,
}: {
  name: string;
  label: string;
  checked?: boolean;
  required?: boolean;
}) {
  return (
    <label className="check">
      <input type="checkbox" name={name} defaultChecked={checked} required={required} />
      <span>{label}</span>
    </label>
  );
}
