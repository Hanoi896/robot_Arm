using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Sensors;
using System.Collections.Generic;

// 파일 이름이 'RobotAgent.cs'인 것과 같이, 클래스 이름도 반드시 'RobotAgent'여야 합니다.
public class RobotAgent : Agent
{
    // =================================================================
    // 1. 변수 선언 (Inspector 창에서 연결할 오브젝트들)
    // =================================================================

    [Header("Robot Parts")]
    public List<ArticulationBody> armJoints; // A1부터 A6까지
    public ArticulationBody leftGripper;
    public ArticulationBody rightGripper;

    [Header("Target Objects")]
    public Transform target; // 잡아야 할 물체
    public Transform goal;   // 물체를 가져다 놓을 목표 지점
    public Transform spawnPlatform; // TargetCube가 생성될 플랫폼 (테이블)

    private float gripperUpperLimit;

    // =================================================================
    // 2. 초기화 (게임 시작 시 1회만 호출)
    // =================================================================
    public override void Initialize()
    {
        var drive = leftGripper.xDrive;
        gripperUpperLimit = drive.upperLimit;
    }

    // =================================================================
    // 3. 에피소드 시작 (매 학습 시도 시작 시 호출)
    // =================================================================
    public override void OnEpisodeBegin()
    {
        // 모든 팔 관절 리셋
        foreach (var joint in armJoints)
        {
            var drive = joint.xDrive;
            drive.target = 0f;
            joint.xDrive = drive;
            joint.jointPosition = new ArticulationReducedSpace(0f);
            joint.jointVelocity = new ArticulationReducedSpace(0f);
        }

        // 그리퍼를 연 상태로 리셋
        var gripperDrive = leftGripper.xDrive;
        gripperDrive.target = gripperUpperLimit;
        leftGripper.xDrive = gripperDrive;
        rightGripper.xDrive = gripperDrive;

        // 타겟 큐브 물리 효과 초기화
        Rigidbody targetRb = target.GetComponent<Rigidbody>();
        targetRb.velocity = Vector3.zero;
        targetRb.angularVelocity = Vector3.zero;

        // spawnPlatform(테이블) 위 랜덤한 위치에 타겟 큐브 생성
        Vector3 platformSize = spawnPlatform.localScale;
        Vector3 platformPosition = spawnPlatform.position;
        float randomX = Random.Range(-platformSize.x / 2.1f, platformSize.x / 2.1f);
        float randomZ = Random.Range(-platformSize.z / 2.1f, platformSize.z / 2.1f);
        float targetHeight = target.localScale.y;
        target.position = new Vector3(randomX, platformSize.y + targetHeight / 2, randomZ) + platformPosition;
        target.rotation = Quaternion.Euler(0, Random.Range(0f, 360f), 0);
    }

    // =================================================================
    // 4. 관측 (AI의 '눈' 역할)
    // =================================================================
    public override void CollectObservations(VectorSensor sensor)
    {
        // 17개의 관측값 수집
        foreach (var joint in armJoints)
        {
            sensor.AddObservation(joint.jointPosition / 180f);
        }
        sensor.AddObservation(leftGripper.jointPosition / gripperUpperLimit);
        sensor.AddObservation(transform.InverseTransformPoint(target.position));
        sensor.AddObservation(transform.InverseTransformPoint(goal.position));
        sensor.AddObservation(transform.InverseTransformPoint(leftGripper.transform.position));
        
        // [업그레이드된 감각] 그리퍼와 타겟 사이의 거리를 직접 관측
        sensor.AddObservation(Vector3.Distance(leftGripper.transform.position, target.position));
    }

    // =================================================================
    // 5. 행동 및 보상 (AI의 '뇌'와 '동기부여' 역할)
    // =================================================================
    public override void OnActionReceived(ActionBuffers actions)
    {
        // --- 행동 실행 ---
        var continuousActions = actions.ContinuousActions;
        int i = 0;
        foreach (var joint in armJoints)
        {
            RotateJoint(joint, continuousActions[i++]);
        }
        ControlGripper(continuousActions[i]);

        // --- 업그레이드된 보상 함수 ---
        // 그리퍼가 타겟에 가까워질수록 작은 보상 (당근)
        float distanceToTarget = Vector3.Distance(leftGripper.transform.position, target.position);
        AddReward(0.1f * (1.0f - Mathf.Clamp01(distanceToTarget / 2.0f))); // 거리가 0에 가까워질수록 0.1에 가까운 보상

        // 타겟을 잡고 목표 지점에 가까워질수록 더 큰 보상 (더 큰 당근)
        float distanceToGoal = Vector3.Distance(target.position, goal.position);
        if (distanceToTarget < 0.1f) // 타겟을 거의 잡았다면
        {
            AddReward(0.3f * (1.0f - Mathf.Clamp01(distanceToGoal / 3.0f)));
        }

        // 매 스텝마다 작은 벌점 (시간 패널티, 채찍)
        AddReward(-0.0005f);

        // 목표 달성 시 매우 큰 보상 및 에피소드 종료
        if (distanceToGoal < 0.1f)
        {
            SetReward(2.0f);
            EndEpisode();
        }
        
        // 실패 시 큰 벌점 및 에피소드 종료
        if (target.position.y < -0.1f) // 테이블 아래로 떨어지면
        {
            SetReward(-1.0f);
            EndEpisode();
        }
    }
    
    // =================================================================
    // 6. 헬퍼 함수 (행동을 실행하는 세부 로직)
    // =================================================================

    void RotateJoint(ArticulationBody joint, float action)
    {
        var drive = joint.xDrive;
        drive.target += action * 10f;
        drive.target = Mathf.Clamp(drive.target, drive.lowerLimit, drive.upperLimit);
        joint.xDrive = drive;
    }

    void ControlGripper(float action)
    {
        var drive = leftGripper.xDrive;
        drive.target += action * 0.01f;
        drive.target = Mathf.Clamp(drive.target, drive.lowerLimit, drive.upperLimit);
        leftGripper.xDrive = drive;
        rightGripper.xDrive = drive;
    }
}