using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class IntersectionTest : MonoBehaviour
{
    public RectTransform lineOne;
    public RectTransform lineTwo;

    private void OnDrawGizmos()
    {
        Gizmos.color = Color.red;
        Ray lineOneRay = new Ray(lineOne.position, lineOne.right);
        Gizmos.DrawRay(lineOneRay.origin, lineOneRay.direction * 1000);

        Gizmos.color = Color.green;
        Ray lineTwoRay = new Ray(lineTwo.position, lineTwo.right);
        Gizmos.DrawRay(lineTwoRay.origin, lineTwoRay.direction * 1000);

        Gizmos.color = Color.cyan;

        
        float angle = Vector3.Angle(lineOne.right, lineTwo.right);
        
        Debug.Log(angle);
    }

   
}