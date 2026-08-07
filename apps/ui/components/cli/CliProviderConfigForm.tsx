import React, { useState, useEffect, useCallback } from 'react';
import { AlertTriangle, Terminal } from 'lucide-react';
import { SiGithubcopilot } from '@icons-pack/react-simple-icons';
import { FolderPickerInput } from './FolderPickerInput';

export interface CliProviderConfigOutput {
  provider: 'GITHUB_COPILOT';
  name: string;
  useLoggedInUser: boolean;
  credential: string;
  workingDirectory: string;
  cliPath: string;
  isValid: boolean;
}

interface CliProviderConfigFormProps {
  onChange: (output: CliProviderConfigOutput | null) => void;
  /** Controls whether the form is rendered in a compact inline card layout instead of full modal form. */
  inline?: boolean;
  isEditMode?: boolean;
  initialName?: string;
  initialUseLoggedInUser?: boolean;
  initialCredential?: string;
  initialWorkingDirectory?: string;
  initialCliPath?: string;
}

interface ValidationErrors {
  name?: string;
  credential?: string;
  workingDirectory?: string;
  cliPath?: string;
}

const validate = (
  state: Omit<CliProviderConfigOutput, 'isValid' | 'provider'>,
  isEditMode: boolean,
): ValidationErrors => {
  const errors: ValidationErrors = {};
  if (!state.name.trim()) errors.name = 'Name is required.';
  if (!state.workingDirectory.trim()) errors.workingDirectory = 'Working directory is required.';
  if (!state.cliPath.trim()) errors.cliPath = 'CLI path is required.';
  // In edit mode the credential may be left empty to keep the existing encrypted token.
  if (!isEditMode && !state.useLoggedInUser && !state.credential.trim()) {
    errors.credential = 'Token is required when not using logged-in user.';
  }
  return errors;
};

const FieldError: React.FC<{ message: string }> = ({ message }) => (
  <p className="text-xs text-red-400 flex items-center gap-1 mt-1">
    <AlertTriangle size={11} />
    {message}
  </p>
);

const CliProviderConfigForm: React.FC<CliProviderConfigFormProps> = ({
  onChange,
  inline = false,
  isEditMode = false,
  initialName = '',
  initialUseLoggedInUser = false,
  initialCredential = '',
  initialWorkingDirectory = '',
  initialCliPath = '',
}) => {
  const [name, setName] = useState(initialName);
  const [useLoggedInUser, setUseLoggedInUser] = useState(initialUseLoggedInUser);
  const [credential, setCredential] = useState(initialCredential);
  const [workingDirectory, setWorkingDirectory] = useState(initialWorkingDirectory);
  const [cliPath, setCliPath] = useState(initialCliPath);
  const [errors, setErrors] = useState<ValidationErrors>({});

  const buildOutput = useCallback((): CliProviderConfigOutput | null => {
    const state = { name, useLoggedInUser, credential, workingDirectory, cliPath };
    const validationErrors = validate(state, isEditMode);
    const isValid = Object.keys(validationErrors).length === 0;

    setErrors(validationErrors);

    if (!isValid) return null;

    return {
      provider: 'GITHUB_COPILOT',
      ...state,
      isValid: true,
    };
  }, [name, useLoggedInUser, credential, workingDirectory, cliPath, isEditMode]);

  useEffect(() => {
    onChange(buildOutput());
  }, [buildOutput, onChange]);

  const updateField = useCallback(
    <K extends keyof Omit<CliProviderConfigOutput, 'isValid' | 'provider'>>
    (field: K, value: Omit<CliProviderConfigOutput, 'isValid' | 'provider'>[K]) => {
      setErrors(prev => ({ ...prev, [field]: undefined }));
      switch (field) {
        case 'name':
          setName(value as string);
          break;
        case 'useLoggedInUser':
          setUseLoggedInUser(value as boolean);
          if (value) setCredential('');
          break;
        case 'credential':
          setCredential(value as string);
          break;
        case 'workingDirectory':
          setWorkingDirectory(value as string);
          break;
        case 'cliPath':
          setCliPath(value as string);
          break;
      }
    },
    []
  );

  if (inline) {
    return (
      <div className="space-y-4">
        <div className="space-y-1.5">
          <label className="text-[10px] font-bold text-textMuted uppercase tracking-widest">
            Connection Name
          </label>
          <input
            type="text"
            value={name}
            onChange={e => updateField('name', e.target.value)}
            placeholder="e.g. My Copilot CLI"
            className="w-full bg-background border border-border rounded-lg px-3 py-2.5 text-sm text-text placeholder:text-textMuted focus:outline-none focus:border-primary"
          />
          {errors.name && <FieldError message={errors.name} />}
        </div>

        <div className="space-y-1.5">
          <label className="text-[10px] font-bold text-textMuted uppercase tracking-widest">
            Authentication
          </label>
          <label className="flex items-center gap-3 cursor-pointer select-none">
            <div
              role="checkbox"
              aria-checked={useLoggedInUser}
              tabIndex={0}
              onClick={() => updateField('useLoggedInUser', !useLoggedInUser)}
              onKeyDown={e => e.key === ' ' && updateField('useLoggedInUser', !useLoggedInUser)}
              className={`w-9 h-5 rounded-full transition-colors duration-150 relative cursor-pointer focus:outline-none focus-visible:ring-2 focus-visible:ring-primary/60 ${
                useLoggedInUser ? 'bg-primary' : 'bg-border'
              }`}
            >
              <span
                className={`absolute top-0.5 left-0.5 w-4 h-4 rounded-full bg-white shadow transition-transform duration-150 ${
                  useLoggedInUser ? 'translate-x-4' : 'translate-x-0'
                }`}
              />
            </div>
            <span className="text-sm font-medium text-text">Use logged-in user</span>
          </label>
          {!useLoggedInUser && (
            <input
              type="password"
              value={credential}
              onChange={e => updateField('credential', e.target.value)}
              placeholder="ghp_••••••••••••••••••••••••••••••••••••••"
              autoComplete="new-password"
              className="mt-2 w-full bg-background border border-border rounded-lg px-3 py-2.5 text-sm text-text placeholder:text-textMuted focus:outline-none focus:border-primary font-mono"
            />
          )}
          {errors.credential && <FieldError message={errors.credential} />}
        </div>

        <div className="space-y-1.5">
          <label className="text-[10px] font-bold text-textMuted uppercase tracking-widest">
            Working Directory
          </label>
          <FolderPickerInput
            value={workingDirectory}
            onChange={value => updateField('workingDirectory', value)}
            placeholder="/home/user/projects or C:\projects"
            className="flex-1 bg-background border border-border rounded-lg px-3 py-2.5 text-sm text-text placeholder:text-textMuted focus:outline-none focus:border-primary font-mono"
          />
          {errors.workingDirectory && <FieldError message={errors.workingDirectory} />}
        </div>

        <div className="space-y-1.5">
          <label className="text-[10px] font-bold text-textMuted uppercase tracking-widest">
            CLI Path
          </label>
          <input
            type="text"
            value={cliPath}
            onChange={e => updateField('cliPath', e.target.value)}
            placeholder="/usr/local/bin/gh or C:\Program Files\GitHub CLI\gh.exe"
            className="w-full bg-background border border-border rounded-lg px-3 py-2.5 text-sm text-text placeholder:text-textMuted focus:outline-none focus:border-primary font-mono"
          />
          {errors.cliPath && <FieldError message={errors.cliPath} />}
        </div>
      </div>
    );
  }

  return (
    <div className="space-y-5">
      {/* Provider indicator */}
      <div className="inline-flex items-center gap-2 px-3 py-2 bg-surfaceHighlight border border-border rounded-lg text-sm text-text">
        <SiGithubcopilot size={16} color="#E8E8E8" />
        GitHub Copilot
      </div>

      {/* Connection Name */}
      <div className="space-y-1.5">
        <label className="text-[10px] font-bold text-textMuted uppercase tracking-widest">
          Connection Name
        </label>
        <input
          type="text"
          value={name}
          onChange={e => updateField('name', e.target.value)}
          placeholder="e.g. My Copilot CLI"
          className="w-full bg-background border border-border rounded-lg px-3 py-2.5 text-sm text-text placeholder:text-textMuted focus:outline-none focus:border-primary"
        />
        {errors.name && <FieldError message={errors.name} />}
      </div>

      {/* Authentication */}
      <div className="space-y-3">
        <label className="text-[10px] font-bold text-textMuted uppercase tracking-widest">
          Authentication
        </label>

        <label className="flex items-center gap-3 cursor-pointer select-none">
          <div
            role="checkbox"
            aria-checked={useLoggedInUser}
            tabIndex={0}
            onClick={() => updateField('useLoggedInUser', !useLoggedInUser)}
            onKeyDown={e => e.key === ' ' && updateField('useLoggedInUser', !useLoggedInUser)}
            className={`w-9 h-5 rounded-full transition-colors duration-150 relative cursor-pointer focus:outline-none focus-visible:ring-2 focus-visible:ring-primary/60 ${
              useLoggedInUser ? 'bg-primary' : 'bg-border'
            }`}
          >
            <span
              className={`absolute top-0.5 left-0.5 w-4 h-4 rounded-full bg-white shadow transition-transform duration-150 ${
                useLoggedInUser ? 'translate-x-4' : 'translate-x-0'
              }`}
            />
          </div>
          <div>
            <span className="text-sm font-medium text-text">Use logged-in user</span>
            <p className="text-xs text-textMuted">
              Use the GitHub account currently authenticated on this machine.
            </p>
          </div>
        </label>

        {!useLoggedInUser && (
          <div className="space-y-1.5">
            <label className="text-[10px] font-bold text-textMuted uppercase tracking-widest">
              GitHub Token
            </label>
            <input
              type="password"
              value={credential}
              onChange={e => updateField('credential', e.target.value)}
              placeholder="ghp_••••••••••••••••••••••••••••••••••••••"
              autoComplete="new-password"
              className="w-full bg-background border border-border rounded-lg px-3 py-2.5 text-sm text-text placeholder:text-textMuted focus:outline-none focus:border-primary font-mono"
            />
            {errors.credential && <FieldError message={errors.credential} />}
          </div>
        )}
      </div>

      {/* Working Directory */}
      <div className="space-y-1.5">
        <label className="text-[10px] font-bold text-textMuted uppercase tracking-widest">
          Working Directory
        </label>
        <FolderPickerInput
          value={workingDirectory}
          onChange={value => updateField('workingDirectory', value)}
          placeholder="/home/user/projects or C:\projects"
          className="flex-1 bg-background border border-border rounded-lg px-3 py-2.5 text-sm text-text placeholder:text-textMuted focus:outline-none focus:border-primary font-mono"
        />
        <p className="text-xs text-textMuted">Absolute path to the working directory on this machine.</p>
        {errors.workingDirectory && <FieldError message={errors.workingDirectory} />}
      </div>

      {/* CLI Path */}
      <div className="space-y-1.5">
        <label className="text-[10px] font-bold text-textMuted uppercase tracking-widest">
          CLI Path
        </label>
        <input
          type="text"
          value={cliPath}
          onChange={e => updateField('cliPath', e.target.value)}
          placeholder="/usr/local/bin/gh or C:\Program Files\GitHub CLI\gh.exe"
          className="w-full bg-background border border-border rounded-lg px-3 py-2.5 text-sm text-text placeholder:text-textMuted focus:outline-none focus:border-primary font-mono"
        />
        <p className="text-xs text-textMuted">
          Absolute path to the GitHub Copilot CLI binary (<code className="bg-surfaceHighlight px-1 rounded">gh</code>) on this machine.
        </p>
        {errors.cliPath && <FieldError message={errors.cliPath} />}
      </div>
    </div>
  );
};

export default CliProviderConfigForm;
