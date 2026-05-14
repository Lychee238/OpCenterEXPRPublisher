# Todo

## P0

- Validate full Publish flow against the live Opcenter environment.
- Confirm whether `CanDeploy` should rely on `LogicalStatus`, `MonitoringStatus`, or a documented host status field.
- Capture and document real failure cases for deploy, scaffold, and start commands.
- Remove or protect default password before sharing the tool outside the current machine.

## P1

- Extract services:
  - `SolutionDiscoveryService`
  - `CompileOrderService`
  - `ReferenceRestoreService`
  - `BuildService`
  - `OpcenterAuthService`
  - `OpcenterPublishService`
- Add unit tests for Excel parsing and App response parsing.
- Add cancellation support for Build and Publish.
- Add configurable PlantId and HostName instead of constants.

## P2

- Persist user settings securely.
- Improve publish stage visuals with colors and progress details.
- Add exportable logs.
- Add dry-run mode for publish commands.
- Add typed DTOs for Opcenter OData responses.

