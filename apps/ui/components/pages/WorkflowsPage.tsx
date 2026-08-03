import React from 'react';
import { useParams, useLocation } from 'react-router-dom';
import { PendingWorkflowTemplate } from '../../types';
import WorkflowBuilder from '../WorkflowBuilder';

const WorkflowsPage: React.FC = () => {
  const { workspaceId } = useParams<{ workspaceId: string }>();
  const location = useLocation();
  const pendingWorkflowTemplate = (location.state as any)?.pendingWorkflowTemplate as PendingWorkflowTemplate | undefined;

  return (
    <div className="flex-1 p-6 overflow-y-auto">
      <WorkflowBuilder workspaceId={workspaceId!} pendingWorkflowTemplate={pendingWorkflowTemplate} />
    </div>
  );
};

export default WorkflowsPage;
