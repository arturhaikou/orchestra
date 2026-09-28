import { WorkflowStepExecution } from '../types';

export function getLatestStepExecution(
  stepExecutions: WorkflowStepExecution[],
  stepIndex: number,
): WorkflowStepExecution | undefined {
  for (let i = stepExecutions.length - 1; i >= 0; i--) {
    if (stepExecutions[i].stepIndex === stepIndex) return stepExecutions[i];
  }
  return undefined;
}

export function updateLatestStepExecutionStatus(
  stepExecutions: WorkflowStepExecution[],
  stepIndex: number,
  status: WorkflowStepExecution['status'],
): WorkflowStepExecution[] {
  const latestExecution = getLatestStepExecution(stepExecutions, stepIndex);
  if (!latestExecution || latestExecution.status === status) return stepExecutions;

  return stepExecutions.map(stepExecution =>
    stepExecution === latestExecution ? { ...stepExecution, status } : stepExecution
  );
}
