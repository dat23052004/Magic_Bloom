using DG.Tweening;
using UnityEngine;

public class TubeController : Singleton<TubeController>
{
    private const float CompletedCapStartDelay = 0.1f;

    [SerializeField] private float liftY = 1.3f;
    [SerializeField] private float liftTime = 0.2f;

    [SerializeField] private Ease liftEase = Ease.OutBack;

    [SerializeField] private float pourAboveReceive = 1.2f;
    [SerializeField] private float sideOffsetAmount = 1f;
    [SerializeField] private float moveSpeed = 8f; // units/sec theo quãng đường POUR

    [Header("Tilt Timing")]
    [SerializeField] private float approachTiltTime = 0.14f;  // tilt angleA (chuẩn bị) trước khi move hoặc khi tới nơi
    [SerializeField] private float minMoveTime = 0.18f;      // thời gian di chuyển ngắn nhất 
    [SerializeField] private Ease moveEase = Ease.InOutSine;
    [SerializeField] private Ease tiltEase = Ease.InOutSine;

    [Header("Angle Ranges (computed from model)")]
    [SerializeField] private float angleA_Min = -25f;         // rót ít -> chuẩn bị nhẹ
    [SerializeField] private float angleA_Max = -45f;         // rót nhiều -> chuẩn bị sâu
    [Header("Pour")]
    [SerializeField, Min(0.1f)] private float pourDuration = 1f;

    [SerializeField] private float winCheckDelay = 1f;

    private TubeView tubeSelected;
    private Vector3 selectedBaseLocalPos;
    private bool locked;
    private Tween currentTween;
    private Sequence seq;
    private Tween winCheckTween;
    public void OnTubeClicked(TubeView tube)
    {
        if (locked || tube == null || tube.model == null || DOTween.IsTweening(tube)) return;
        if (tubeSelected == null)
        {
            Select(tube);
            return;
        }

        if (tubeSelected == tube)
        {
            Deselect();
            return;
        }

        if (Rules.CanPour(tubeSelected.model, tube.model))
            PourWithArc(tubeSelected, tube);
        else
            SwitchSelect(tubeSelected, tube);
    }

    private int GetTubeIndex(TubeView view)
    {
        var views = LevelManager.Ins?.CurrentViews;
        if (views == null) return -1;
        return views.IndexOf(view);
    }

    private Tween MoveLift(TubeView view, Vector3 destination, SfxCue? sound = null)
    {
        Transform tube = view.transform;
        float previousY = 0f;
        return tube.DOLocalMove(destination, liftTime).SetEase(liftEase)
            .OnStart(() =>
            {
                previousY = tube.localPosition.y;
                if (sound.HasValue) AudioManager.Ins.PlaySFX(sound.Value);
            })
            .OnUpdate(() =>
            {
                float y = tube.localPosition.y;
                view.OnLiftStep(y - previousY);
                previousY = y;
            });
    }

    private void Select(TubeView tube)
    {
        AudioManager.Ins.PlaySFX(SfxCue.BottleUp);
        if (LevelManager.Ins.IsShuffleSelectMode)
        {
            LevelManager.Ins.ShuffleTube(GetTubeIndex(tube));
            return; // không pour
        }
        KillTween();

        tubeSelected = tube;
        selectedBaseLocalPos = tubeSelected.transform.localPosition;

        tubeSelected.BoostSortingForPour();

        locked = true;

        currentTween = MoveLift(tube, selectedBaseLocalPos + Vector3.up * liftY)
            .OnComplete(() => locked = false);
    }

    private void Deselect()
    {
        if (tubeSelected == null) return;
        AudioManager.Ins.PlaySFX(SfxCue.BottleDown);
        tubeSelected.RestoreSortingAfterPour();
        KillTween();
        currentTween = MoveLift(tubeSelected, selectedBaseLocalPos)
           .OnComplete(() =>
           {
               tubeSelected = null;
               locked = false;
           });
    }

    private void SwitchSelect(TubeView from, TubeView to)
    {
        KillTween();
        locked = true;

        Vector3 fromBase = selectedBaseLocalPos;
        Vector3 toBase = to.transform.localPosition;
        from.RestoreSortingAfterPour();
        to.BoostSortingForPour();
        seq = DOTween.Sequence();

        seq.Append(MoveLift(from, fromBase, SfxCue.BottleDown));
        seq.Join(MoveLift(to, toBase + Vector3.up * liftY, SfxCue.BottleUp));

        seq.OnComplete(() =>
        {
            tubeSelected = to;
            selectedBaseLocalPos = toBase;
            locked = false;
        });

        currentTween = seq;
    }
    

    private void PourWithArc(TubeView from, TubeView to)
    {
        KillTween();
        KillSeq();
        locked = true;

        // base/lift theo LOCAL như demo
        Vector3 basePos = selectedBaseLocalPos;
        Vector3 liftPos = basePos + Vector3.up * liftY;

        // ép tube đang lift (tránh sai pose)
        from.transform.localPosition = liftPos;
        from.transform.localRotation = Quaternion.identity;

        Transform tube = from.transform;
        Transform pour = from.GetPourPointForTarget(to.receivePoint);
        Transform receive = to.receivePoint;

        // lưu pose lift hiện tại (WORLD) để về lại lift trước khi hạ
        Vector3 liftWorldPos = tube.position;
        Quaternion liftWorldRot = tube.rotation;

        float dir = pour == from.pourPoint_Right ? 1f : -1f;
        float approachAngle = -dir * ComputeAngleA(from.model);

        seq = DOTween.Sequence().SetLink(from.gameObject);
        seq.Append(MoveToPourSpot(from, pour, receive, pourAboveReceive, sideOffsetAmount,
            approachAngle, moveSpeed, approachTiltTime, minMoveTime));
        seq.Append(CreatePourFlowTween(from, to, pour, dir, approachAngle));
        seq.OnKill(() =>
        {
            if (tubeSelected != from) return;
            if (to != null) to.Refresh();
            if (from != null)
            {
                tube.localPosition = basePos;
                tube.localRotation = Quaternion.identity;
                from.RestoreSortingAfterPour();
                from.Refresh();
            }
            tubeSelected = null;
            locked = false;
        });

        // Sau khi pour xong → unlock ngay, check win, rồi return animation chạy riêng
        seq.AppendCallback(() =>
        {
            if (Rules.IsCompleted(to.model))
            {
                HandleCompletedTube(to);
            }

            tubeSelected = null;
            locked = false;

            float backRotDur = 0.18f;
            float backMoveDur = 0.25f;

            var returnSeq = DOTween.Sequence().SetLink(from.gameObject).SetTarget(from);
            returnSeq.Append(tube.DORotateQuaternion(liftWorldRot, backRotDur).SetEase(tiltEase)
                .OnUpdate(() => from.DrawLiquid(from.FillHeight)));
            returnSeq.Append(tube.DOMove(liftWorldPos, backMoveDur).SetEase(moveEase));
            returnSeq.Append(MoveLift(from, basePos));
            returnSeq.OnComplete(() =>
            {
                from.RestoreSortingAfterPour();
            });
        });

        currentTween = seq;

    }

    private void HandleCompletedTube(TubeView completedTube)
    {
        ComboTracker.Ins.RegisterSuccessfulPour();
        float scoreDelay = PlayCompletedTubeVfx(completedTube);
        ScheduleCompletionScore(completedTube, scoreDelay*0.8f);
        ScheduleWinCheck();
    }

    private void ScheduleCompletionScore(TubeView completedTube, float delay)
    {
        if (delay <= 0f)
        {
            AwardCompletionScore(completedTube);
            return;
        }

        DOVirtual.DelayedCall(delay, () => AwardCompletionScore(completedTube));
    }

    private void AwardCompletionScore(TubeView completedTube)
    {
        ScoreManager scoreManager = ScoreManager.Ins;
        if (scoreManager == null) return;

        int reward = scoreManager.GetTubeCompletionReward();
        if (reward <= 0) return;

        if (UIManager.Ins != null
            && UIManager.Ins.TryPlayTubeCompleteScoreBurst(completedTube.receivePoint.position, reward))
        {
            return;
        }

        scoreManager.AddStars(reward);
    }

    private static float PlayCompletedTubeVfx(TubeView completedTube)
    {
        float capDuration = completedTube != null ? completedTube.GetCapAnimationDuration() : 0f;
        var vfx = completedTube.GetComponent<TubeZigZagVFX>();
        if (vfx == null)
        {
            completedTube.AnimateCap();
            return capDuration;
        }

        vfx.Play();
        DOVirtual.DelayedCall(vfx.moveTime + CompletedCapStartDelay, completedTube.AnimateCap);
        return vfx.moveTime + CompletedCapStartDelay + capDuration;
    }

    private void ScheduleWinCheck()
    {
        if (winCheckTween != null && winCheckTween.IsActive())
        {
            winCheckTween.Kill();
        }

        winCheckTween = DOVirtual.DelayedCall(winCheckDelay, () =>
        {
            if (LevelManager.Ins.IsWin()) UIManager.Ins?.OnGameStateChanged(GameState.Win);
        });
    }

    private Tween MoveToPourSpot(TubeView from, Transform pour, Transform receive, float upOffset
     , float sideOffset, float angleA, float speed, float approachTiltTime, float minMoveTime)
    {
        Transform tube = from.transform;
        Vector3 startTubePos = tube.position;
        Quaternion startRot = tube.rotation;
        Vector3 startPourPos = pour.position;

        // Keep the spout on the pouring side even when both tubes share a column.
        float dirX = -Mathf.Sign(pour.localPosition.x);

        Vector3 approachPourPos = receive.position + Vector3.up * upOffset + Vector3.right * dirX * sideOffset;
        float d = Vector3.Distance(startPourPos, approachPourPos);
        float moveDur = (speed <= 0f || d <= 0.000001f) ? 0f : d / speed;
        float duration = Mathf.Max(moveDur, approachTiltTime, minMoveTime);
        float tiltReachRatio = (duration <= 0.000001f) ? 1f : Mathf.Clamp01(approachTiltTime / duration);
        return DOVirtual.Float(0f, 1f, duration, t01 =>
            {
                float uMove = DOVirtual.EasedValue(0f, 1f, t01, moveEase);
                Vector3 pourPos = Vector3.Lerp(startPourPos, approachPourPos, uMove);

                float reach = (tiltReachRatio <= 0.000001f) ? 1f : Mathf.Clamp01(t01 / tiltReachRatio);
                float uRot = DOVirtual.EasedValue(0f, 1f, reach, tiltEase);
                float zAngle = Mathf.Lerp(0f, angleA, uRot);
                ApplyPoseKeepPour(tube, startTubePos, startRot, startPourPos, pourPos, zAngle);
                from.DrawLiquid(from.FillHeight);
            }).SetEase(Ease.Linear);
    }

    private void ApplyPoseKeepPour(Transform tube, Vector3 startTubePos, Quaternion startRot,
    Vector3 startPourPos, Vector3 pourPos, float zAngle)
    {
        Quaternion rot = Quaternion.Euler(0f, 0f, zAngle);
        tube.rotation = rot;

        Vector3 offset = rot * Quaternion.Inverse(startRot) * (startTubePos - startPourPos);
        tube.position = pourPos + offset;
    }

    private Tween CreatePourFlowTween(TubeView from, TubeView to, Transform lip, float direction, float approachAngle)
    {
        const float start = 0.15f;
        const float stop = 0.75f;
        const float flight = 0.15f;
        const float release = stop - 0.03f;

        Transform tube = from.transform;
        Vector3 tubePos = default;
        Quaternion rotation = default;
        Vector3 lipPos = default;
        // Leave space for the HUD when the receiving tube is in the upper row.
        Camera cam = Camera.main;
        float halfHeight = Vector3.Distance(tube.position, from.receivePoint.position);
        float boardTop = cam.transform.position.y + cam.orthographicSize * 0.74f;
        float recoveryY = Mathf.Min(to.receivePoint.position.y + halfHeight, boardTop - halfHeight);
        float fromStart = from.FillHeight;
        float toStart = to.FillHeight;
        Color color = default;

        Tween flow = DOVirtual.Float(0f, 1f, pourDuration, t =>
        {
            // Delay the receiving level by the time it takes the jet to reach the surface.
            float drained = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, stop, t));
            float received = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, stop, t - flight));
            float sourceHeight = Mathf.Lerp(fromStart, from.FillHeight, drained);
            float targetHeight = Mathf.Lerp(toStart, to.FillHeight, received);

            // Narrow the contact at the rim as the last of the top colour leaves.
            float contact = Mathf.SmoothStep(0f, 1f, (stop - t) / flight);
            float angle = Mathf.SmoothStep(approachAngle, -direction * from.PourAngle(sourceHeight, lip, contact), t / start);
            Vector3 spout = lipPos;
            spout.x = Mathf.Lerp(lipPos.x, to.receivePoint.position.x, Mathf.SmoothStep(0f, 0.8f, t / stop));
            ApplyPoseKeepPour(tube, tubePos, rotation, lipPos, spout, angle);

            // After detachment the jet falls from its last position, while the lip rises.
            if (t > release)
            {
                float recovery = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(release, 1f, t));
                tube.rotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(angle, approachAngle, recovery));
                Vector3 position = tube.position;
                position.y = Mathf.Lerp(position.y, recoveryY, recovery);
                tube.position = position;
            }

            float head = (t - start) / flight;
            float tail = (t - stop) / flight;
            float outflow = Mathf.SmoothStep(0f, 1f, head) * contact;
            float impact = Mathf.SmoothStep(0f, 1f, (t - start - flight) / 0.06f)
                         * Mathf.SmoothStep(0f, 1f, (1f - t) / (1f - stop));
            from.DrawLiquid(sourceHeight, outflow: outflow);
            to.DrawLiquid(targetHeight, impact);
            if (head > 0f && tail < 1f)
                to.ShowStream(spout, color, targetHeight, head, tail, impact);
            else
                to.HideStream();
        })
        .SetEase(Ease.Linear)
        .OnStart(() =>
        {
            tubePos = tube.position;
            rotation = tube.rotation;
            lipPos = lip.position;
            from.model.GetTop(out var segment);
            color = ColorPalette.GetColor(segment.colorId);
            LevelManager.Ins?.RecordMode(GetTubeIndex(from), GetTubeIndex(to), segment);
            Rules.Pour(from.model, to.model);

            // The source keeps its previous colour stack until the top layer has drained.
            to.Refresh();
        })
        .OnComplete(() =>
        {
            from.Refresh();
            to.Refresh();
        });

        // Keep both cues on the same timeline as the jet, including pauses and cancellation.
        return DOTween.Sequence().Append(flow)
            .InsertCallback(start * pourDuration, () => AudioManager.Ins.PlaySFX(SfxCue.WaterPour))
            .InsertCallback((start + flight) * pourDuration, () => AudioManager.Ins.PlaySFX(SfxCue.WaterSplash));
    }

    private float ComputeAngleA(TubeModel model)
    {
        if (!model.GetTop(out var topSeg)) return 0f;

        float amount01 = Mathf.Clamp01((float)model.filledAmount / model.capacity);
        return Mathf.Abs(Mathf.Lerp(angleA_Max, angleA_Min, amount01));
    }

    void KillSeq()
    {
        if (seq != null && seq.IsActive()) seq.Kill();
        seq = null;
    }

    private void KillTween()
    {
        if (currentTween != null && currentTween.IsActive())
            currentTween.Kill();
        currentTween = null;

        if (winCheckTween != null && winCheckTween.IsActive())
            winCheckTween.Kill();
        winCheckTween = null;
    }

}
